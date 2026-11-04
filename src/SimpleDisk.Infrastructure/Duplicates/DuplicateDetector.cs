using System.Buffers;
using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Core.Duplicates;
using SimpleDisk.Core.Enums;
using SimpleDisk.Core.Indexing;
using SimpleDisk.Core.Models;
using SimpleDisk.Core.Policies;

namespace SimpleDisk.Infrastructure.Duplicates;

/// <summary>
/// Multi-stage exact duplicate detector:
/// 1. Candidate filter -> 2. Size grouping -> 3. Hard-link collapse -> 4. Partial 64KB hash -> 5. Full SHA-256 -> 6. Optional byte-compare + keeper policy.
/// </summary>
public sealed class DuplicateDetector : IDuplicateDetector, IDisposable
{
    private const int PartialChunkBytes = 64 * 1024;
    private const int StreamBufferSize = 128 * 1024;
    private const FileAttributes CloudRecallOnDataAccess = (FileAttributes)0x00400000;
    private const FileAttributes CloudPinnedUnpinnedMask = FileAttributes.Offline | FileAttributes.ReparsePoint | CloudRecallOnDataAccess;

    private readonly IProtectedPathPolicy _protectedPathPolicy;
    private readonly IHashCacheStore _hashCacheStore;
    private readonly ILogger<DuplicateDetector> _logger;
    private readonly object _syncLock = new();
    private CancellationTokenSource? _activeCts;

    public DuplicateDetector(
        IProtectedPathPolicy protectedPathPolicy,
        IHashCacheStore hashCacheStore,
        ILogger<DuplicateDetector> logger)
    {
        _protectedPathPolicy = protectedPathPolicy ?? throw new ArgumentNullException(nameof(protectedPathPolicy));
        _hashCacheStore = hashCacheStore ?? throw new ArgumentNullException(nameof(hashCacheStore));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public DuplicateScanResult? LatestResult { get; private set; }

    public bool IsScanning { get; private set; }

    public event EventHandler<DuplicateScanResult>? DuplicateScanCompleted;

    public void CancelCurrentScan()
    {
        lock (_syncLock)
        {
            try
            {
                _activeCts?.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }

    public async Task<DuplicateScanResult> FindDuplicatesAsync(
        ScanSession session,
        DuplicateScanOptions options,
        IProgress<DuplicateScanProgressDto>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(options);

        CancellationTokenSource linkedCts;
        lock (_syncLock)
        {
            _activeCts?.Cancel();
            _activeCts?.Dispose();
            _activeCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            linkedCts = _activeCts;
            IsScanning = true;
        }

        var token = linkedCts.Token;

        try
        {
            var stopwatch = Stopwatch.StartNew();
            var rootPath = session.Drive.RootPath;
            var volumeId = session.Drive.VolumeId;
            var supportsHardLinks = session.Drive.SupportsHardLinks;
            long bytesHashed = 0;

            var candidates = CollectCandidates(session, options);
            var candidateCount = candidates.Count;

            progress?.Report(new DuplicateScanProgressDto(
                DuplicateScanStage.SizeGrouping,
                "Grouping by exact file size...",
                0,
                candidateCount,
                bytesHashed,
                stopwatch.Elapsed));

            var sizeGroups = candidates
                .GroupBy(c => c.SizeBytes)
                .Where(g => g.Count() > 1)
                .Select(g => g.ToList())
                .ToList();

            var sizeMatchedCount = sizeGroups.Sum(g => g.Count);
            var hardLinksCollapsed = 0;

            if (supportsHardLinks)
            {
                progress?.Report(new DuplicateScanProgressDto(
                    DuplicateScanStage.HardLinkFilter,
                    "Collapsing NTFS hard links...",
                    sizeMatchedCount,
                    candidateCount,
                    bytesHashed,
                    stopwatch.Elapsed));

                var filteredSizeGroups = new List<List<DuplicateFileCandidate>>(sizeGroups.Count);
                foreach (var group in sizeGroups)
                {
                    token.ThrowIfCancellationRequested();
                    var seenHardLinkIds = new HashSet<ulong>();
                    var kept = new List<DuplicateFileCandidate>(group.Count);

                    foreach (var candidate in group)
                    {
                        if (Win32HardLinkDetector.TryGetHardLinkInfo(candidate.FullPath, out var fileId, out var linkCount) &&
                            linkCount > 1 &&
                            fileId != 0)
                        {
                            if (!seenHardLinkIds.Add(fileId))
                            {
                                hardLinksCollapsed++;
                                continue;
                            }

                            kept.Add(candidate with
                            {
                                HardLinkFileId = fileId,
                                HardLinkCount = linkCount
                            });
                        }
                        else
                        {
                            kept.Add(candidate);
                        }
                    }

                    if (kept.Count > 1)
                    {
                        filteredSizeGroups.Add(kept);
                    }
                }

                sizeGroups = filteredSizeGroups;
            }

            // Stage 4: Partial hash (first 64 KB + last 64 KB)
            var partialMatchedGroups = new List<List<DuplicateFileCandidate>>();
            var partialProcessed = 0;

            foreach (var group in sizeGroups)
            {
                token.ThrowIfCancellationRequested();
                var byPartialHash = new Dictionary<string, List<DuplicateFileCandidate>>(StringComparer.Ordinal);

                foreach (var candidate in group)
                {
                    token.ThrowIfCancellationRequested();
                    partialProcessed++;

                    if (partialProcessed % 25 == 0)
                    {
                        progress?.Report(new DuplicateScanProgressDto(
                            DuplicateScanStage.PartialHashing,
                            "Computing 64 KB head/tail hashes...",
                            partialProcessed,
                            sizeMatchedCount,
                            bytesHashed,
                            stopwatch.Elapsed));
                    }

                    var (partialHash, partialBytesRead) = await ComputePartialHashHexAsync(candidate.FullPath, candidate.SizeBytes, token)
                        .ConfigureAwait(false);
                    bytesHashed += partialBytesRead;

                    if (partialHash is null)
                    {
                        continue;
                    }

                    if (!byPartialHash.TryGetValue(partialHash, out var bucket))
                    {
                        bucket = [];
                        byPartialHash[partialHash] = bucket;
                    }

                    bucket.Add(candidate);
                }

                foreach (var bucket in byPartialHash.Values)
                {
                    if (bucket.Count > 1)
                    {
                        partialMatchedGroups.Add(bucket);
                    }
                }
            }

            var partialMatchedCount = partialMatchedGroups.Sum(g => g.Count);

            // Stage 5: Full SHA-256 hash (with SQLite cache)
            var volumeCache = options.UseHashCache
                ? await _hashCacheStore.GetVolumeCacheAsync(volumeId, token).ConfigureAwait(false)
                : new Dictionary<string, CachedFileHashEntry>(StringComparer.OrdinalIgnoreCase);

            var duplicateGroups = new List<DuplicateGroup>();
            var cacheSaveBatch = new List<CachedFileHashEntry>();
            var fullHashedCount = 0;
            var cacheHits = 0;

            foreach (var group in partialMatchedGroups)
            {
                token.ThrowIfCancellationRequested();
                var byFullHash = new Dictionary<string, List<DuplicateFileCandidate>>(StringComparer.Ordinal);

                foreach (var candidate in group)
                {
                    token.ThrowIfCancellationRequested();
                    var relativePath = GetVolumeRelativePath(rootPath, candidate.FullPath);

                    string? fullHash = null;
                    if (options.UseHashCache &&
                        volumeCache.TryGetValue(relativePath, out var cachedEntry) &&
                        cachedEntry.SizeBytes == candidate.SizeBytes &&
                        cachedEntry.LastModifiedTicks == candidate.LastModifiedUtc.Ticks)
                    {
                        fullHash = cachedEntry.HashHex;
                        cacheHits++;
                    }
                    else
                    {
                        fullHash = await ComputeFullSha256HexAsync(candidate.FullPath, token).ConfigureAwait(false);
                        if (fullHash is not null)
                        {
                            bytesHashed += candidate.SizeBytes;
                            if (options.UseHashCache)
                            {
                                cacheSaveBatch.Add(new CachedFileHashEntry(
                                    relativePath,
                                    candidate.SizeBytes,
                                    candidate.LastModifiedUtc.Ticks,
                                    fullHash));
                            }
                        }
                    }

                    if (fullHash is null)
                    {
                        continue;
                    }

                    fullHashedCount++;
                    if (fullHashedCount % 15 == 0)
                    {
                        progress?.Report(new DuplicateScanProgressDto(
                            DuplicateScanStage.FullSha256Hashing,
                            "Computing full SHA-256 checksums...",
                            fullHashedCount,
                            partialMatchedCount,
                            bytesHashed,
                            stopwatch.Elapsed));
                    }

                    if (!byFullHash.TryGetValue(fullHash, out var bucket))
                    {
                        bucket = [];
                        byFullHash[fullHash] = bucket;
                    }

                    bucket.Add(candidate);
                }

                foreach (var (fullHash, bucket) in byFullHash)
                {
                    if (bucket.Count <= 1)
                    {
                        continue;
                    }

                    var verifiedBucket = options.VerifyFirstMatchByteByByte
                        ? await FilterByteIdenticalToFirstAsync(bucket, token).ConfigureAwait(false)
                        : bucket;

                    if (verifiedBucket.Count <= 1)
                    {
                        continue;
                    }

                    var assigned = KeeperSuggestionPolicy.AssignKeeper(verifiedBucket);
                    var keeper = assigned.First(c => c.IsSuggestedKeeper);

                    duplicateGroups.Add(new DuplicateGroup
                    {
                        GroupId = Guid.NewGuid().ToString("N"),
                        HashHex = fullHash,
                        FileSizeBytes = bucket[0].SizeBytes,
                        Files = assigned,
                        SuggestedKeeper = keeper
                    });
                }
            }

            if (options.UseHashCache && cacheSaveBatch.Count > 0)
            {
                await _hashCacheStore.UpsertVolumeHashesAsync(volumeId, cacheSaveBatch, token).ConfigureAwait(false);
            }

            var orderedGroups = duplicateGroups
                .OrderByDescending(g => g.WastedBytes)
                .ThenByDescending(g => g.FileSizeBytes)
                .ToArray();

            var totalReclaimable = orderedGroups.Sum(g => g.WastedBytes);
            var totalDuplicateFiles = orderedGroups.Sum(g => Math.Max(0, g.Files.Count - 1));
            var fullHashMatchedCount = orderedGroups.Sum(g => g.Files.Count);
            stopwatch.Stop();

            progress?.Report(new DuplicateScanProgressDto(
                DuplicateScanStage.Completed,
                "Duplicate scan complete.",
                fullHashedCount,
                candidateCount,
                bytesHashed,
                stopwatch.Elapsed));

            _logger.LogInformation(
                "Duplicate scan completed in {ElapsedMs} ms: Candidates={CandidateCount}, SizeMatched={SizeMatched}, HardLinksCollapsed={HardLinksCollapsed}, Groups={GroupCount}, ReclaimableBytes={ReclaimableBytes}, CacheHits={CacheHits}.",
                stopwatch.ElapsedMilliseconds,
                candidateCount,
                sizeMatchedCount,
                hardLinksCollapsed,
                orderedGroups.Length,
                totalReclaimable,
                cacheHits);

            var result = new DuplicateScanResult
            {
                ScanSessionId = session.Id,
                Groups = orderedGroups,
                TotalDuplicateFiles = totalDuplicateFiles,
                TotalReclaimableBytes = totalReclaimable,
                InitialCandidatesCount = candidateCount,
                SizeMatchedCount = sizeMatchedCount,
                HardLinksCollapsedCount = hardLinksCollapsed,
                PartialHashMatchedCount = partialMatchedCount,
                FullHashMatchedCount = fullHashMatchedCount,
                CacheHitsCount = cacheHits,
                Duration = stopwatch.Elapsed
            };

            LatestResult = result;
            DuplicateScanCompleted?.Invoke(this, result);
            return result;
        }
        finally
        {
            lock (_syncLock)
            {
                IsScanning = false;
            }
        }
    }

    private List<DuplicateFileCandidate> CollectCandidates(ScanSession session, DuplicateScanOptions options)
    {
        var results = new List<DuplicateFileCandidate>(capacity: 2048);
        var stack = new Stack<FolderNode>();
        stack.Push(session.RootNode);

        var minSize = Math.Max(1L, options.MinFileSizeBytes);

        while (stack.Count > 0)
        {
            var folder = stack.Pop();
            if (_protectedPathPolicy.IsProtected(folder.FullPath))
            {
                continue;
            }

            foreach (var file in folder.Files)
            {
                if (file.SizeBytes < minSize)
                {
                    continue;
                }

                if ((file.Attributes & (CloudPinnedUnpinnedMask | FileAttributes.System)) != 0)
                {
                    continue;
                }

                var extension = session.Extensions.GetExtension(file.ExtensionId);
                var category = SimpleDisk.Core.Categorization.FileCategoryMap.ClassifyExtension(extension);
                if (options.CategoryFilter.HasValue && category != options.CategoryFilter.Value)
                {
                    continue;
                }

                var fullPath = Path.Combine(folder.FullPath, file.Name);
                if (_protectedPathPolicy.IsProtected(fullPath))
                {
                    continue;
                }

                results.Add(new DuplicateFileCandidate(
                    fullPath,
                    file.Name,
                    folder.FullPath,
                    file.SizeBytes,
                    file.LastModifiedUtc,
                    category,
                    HardLinkFileId: 0,
                    HardLinkCount: 1,
                    IsSuggestedKeeper: false,
                    KeeperReason: string.Empty));
            }

            var children = folder.Subfolders;
            for (var i = children.Count - 1; i >= 0; i--)
            {
                stack.Push(children[i]);
            }
        }

        return results;
    }

    private static async Task<(string? HashHex, long BytesRead)> ComputePartialHashHexAsync(
        string fullPath,
        long sizeBytes,
        CancellationToken cancellationToken)
    {
        byte[] buffer = ArrayPool<byte>.Shared.Rent(PartialChunkBytes);
        long bytesReadTotal = 0;
        try
        {
            await using var stream = new FileStream(
                fullPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete,
                bufferSize: 4096,
                FileOptions.Asynchronous | FileOptions.SequentialScan);

            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

            var firstRead = await ReadUpToAsync(stream, buffer.AsMemory(0, PartialChunkBytes), cancellationToken)
                .ConfigureAwait(false);
            sha.AppendData(buffer, 0, firstRead);
            bytesReadTotal += firstRead;

            if (sizeBytes > PartialChunkBytes)
            {
                var tailOffset = Math.Max(firstRead, sizeBytes - PartialChunkBytes);
                if (tailOffset < stream.Length)
                {
                    stream.Seek(tailOffset, SeekOrigin.Begin);
                    var tailRead = await ReadUpToAsync(stream, buffer.AsMemory(0, PartialChunkBytes), cancellationToken)
                        .ConfigureAwait(false);
                    sha.AppendData(buffer, 0, tailRead);
                    bytesReadTotal += tailRead;
                }
            }

            Span<byte> hashBytes = stackalloc byte[32];
            sha.GetHashAndReset(hashBytes);
            return (Convert.ToHexString(hashBytes), bytesReadTotal);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return (null, bytesReadTotal);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static async Task<string?> ComputeFullSha256HexAsync(
        string fullPath,
        CancellationToken cancellationToken)
    {
        byte[] buffer = ArrayPool<byte>.Shared.Rent(StreamBufferSize);
        try
        {
            await using var stream = new FileStream(
                fullPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete,
                bufferSize: StreamBufferSize,
                FileOptions.Asynchronous | FileOptions.SequentialScan);

            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            while (true)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(0, StreamBufferSize), cancellationToken)
                    .ConfigureAwait(false);
                if (read <= 0)
                {
                    break;
                }

                sha.AppendData(buffer, 0, read);
            }

            Span<byte> hashBytes = stackalloc byte[32];
            sha.GetHashAndReset(hashBytes);
            return Convert.ToHexString(hashBytes);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return null;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static async Task<int> ReadUpToAsync(
        FileStream stream,
        Memory<byte> destination,
        CancellationToken cancellationToken)
    {
        var total = 0;
        while (total < destination.Length)
        {
            var read = await stream.ReadAsync(destination[total..], cancellationToken).ConfigureAwait(false);
            if (read <= 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }

    private static async Task<List<DuplicateFileCandidate>> FilterByteIdenticalToFirstAsync(
        List<DuplicateFileCandidate> candidates,
        CancellationToken cancellationToken)
    {
        if (candidates.Count <= 1)
        {
            return candidates;
        }

        var baseline = candidates[0];
        var verified = new List<DuplicateFileCandidate>(candidates.Count) { baseline };

        for (var i = 1; i < candidates.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await AreFilesByteIdenticalAsync(baseline.FullPath, candidates[i].FullPath, cancellationToken).ConfigureAwait(false))
            {
                verified.Add(candidates[i]);
            }
        }

        return verified;
    }

    private static async Task<bool> AreFilesByteIdenticalAsync(
        string pathA,
        string pathB,
        CancellationToken cancellationToken)
    {
        byte[] bufA = ArrayPool<byte>.Shared.Rent(StreamBufferSize);
        byte[] bufB = ArrayPool<byte>.Shared.Rent(StreamBufferSize);
        try
        {
            await using var streamA = new FileStream(pathA, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, StreamBufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await using var streamB = new FileStream(pathB, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, StreamBufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);

            if (streamA.Length != streamB.Length)
            {
                return false;
            }

            while (true)
            {
                var readA = await ReadUpToAsync(streamA, bufA.AsMemory(0, StreamBufferSize), cancellationToken).ConfigureAwait(false);
                var readB = await ReadUpToAsync(streamB, bufB.AsMemory(0, StreamBufferSize), cancellationToken).ConfigureAwait(false);
                if (readA != readB)
                {
                    return false;
                }

                if (readA == 0)
                {
                    return true;
                }

                if (!bufA.AsSpan(0, readA).SequenceEqual(bufB.AsSpan(0, readB)))
                {
                    return false;
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return false;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(bufA);
            ArrayPool<byte>.Shared.Return(bufB);
        }
    }

    private static string GetVolumeRelativePath(string rootPath, string fullPath)
    {
        try
        {
            return Path.GetRelativePath(rootPath, fullPath).Replace('/', '\\');
        }
        catch
        {
            return fullPath;
        }
    }

    public void Dispose()
    {
        lock (_syncLock)
        {
            _activeCts?.Dispose();
            _activeCts = null;
        }
    }
}
