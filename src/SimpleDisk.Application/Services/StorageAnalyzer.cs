using System.Diagnostics;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Core.Analysis;
using SimpleDisk.Core.Categorization;
using SimpleDisk.Core.Enums;
using SimpleDisk.Core.Indexing;
using SimpleDisk.Core.Models;

namespace SimpleDisk.Application.Services;

/// <summary>
/// High-speed in-memory storage analyzer capable of processing 1M+ file indexes in a single iterative pass.
/// </summary>
public sealed class StorageAnalyzer : IStorageAnalyzer
{
    public StorageAnalysisResult? LatestAnalysis { get; private set; }

    public event EventHandler<StorageAnalysisResult>? AnalysisCompleted;

    public async Task<StorageAnalysisResult> AnalyzeAsync(
        ScanSession session,
        int topFolderCount = 12,
        long minLargeFileBytes = 0,
        int maxLargeFiles = 2500,
        DateTimeOffset? referenceTimeUtc = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        var result = await Task.Run(() => ComputeAnalysis(
            session,
            Math.Max(1, topFolderCount),
            Math.Max(0L, minLargeFileBytes),
            Math.Max(1, maxLargeFiles),
            (referenceTimeUtc ?? DateTimeOffset.UtcNow).UtcDateTime,
            cancellationToken), cancellationToken).ConfigureAwait(false);

        LatestAnalysis = result;
        AnalysisCompleted?.Invoke(this, result);
        return result;
    }

    public Task<IReadOnlyList<LargeFileEntry>> QueryLargeFilesAsync(
        ScanSession session,
        long minSizeBytes,
        FileCategory? categoryFilter = null,
        string? searchQuery = null,
        int maxResults = 5000,
        DateTimeOffset? referenceTimeUtc = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        return Task.Run<IReadOnlyList<LargeFileEntry>>(() =>
        {
            var nowUtc = (referenceTimeUtc ?? DateTimeOffset.UtcNow).UtcDateTime;
            var categoryLookup = FileCategoryMap.BuildExtensionIdLookup(session.Extensions);
            var trimmedSearch = string.IsNullOrWhiteSpace(searchQuery) ? null : searchQuery.Trim();
            var cap = Math.Max(1, maxResults);
            var minHeap = new PriorityQueue<(FolderNode Folder, FileRecord File, FileCategory Category), long>();

            var stack = new Stack<FolderNode>();
            stack.Push(session.RootNode);

            while (stack.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var folder = stack.Pop();
                var files = folder.Files;
                for (var i = 0; i < files.Count; i++)
                {
                    var file = files[i];
                    if (file.SizeBytes < minSizeBytes)
                    {
                        continue;
                    }

                    var cat = file.ExtensionId < categoryLookup.Length
                        ? categoryLookup[file.ExtensionId]
                        : FileCategory.SystemOther;

                    if (categoryFilter.HasValue && cat != categoryFilter.Value)
                    {
                        continue;
                    }

                    if (trimmedSearch is not null &&
                        !file.Name.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase) &&
                        !folder.FullPath.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (minHeap.Count < cap)
                    {
                        minHeap.Enqueue((folder, file, cat), file.SizeBytes);
                    }
                    else if (minHeap.TryPeek(out _, out var smallestSize) && file.SizeBytes > smallestSize)
                    {
                        minHeap.EnqueueDequeue((folder, file, cat), file.SizeBytes);
                    }
                }

                var subfolders = folder.Subfolders;
                for (var i = 0; i < subfolders.Count; i++)
                {
                    stack.Push(subfolders[i]);
                }
            }

            var results = new List<LargeFileEntry>(minHeap.Count);
            while (minHeap.Count > 0)
            {
                var (folder, file, cat) = minHeap.Dequeue();
                results.Add(CreateLargeFileEntry(folder, file, cat, nowUtc));
            }

            results.Reverse();
            return results;
        }, cancellationToken);
    }

    private static StorageAnalysisResult ComputeAnalysis(
        ScanSession session,
        int topFolderCount,
        long minLargeFileBytes,
        int maxLargeFiles,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var root = session.RootNode;
        var rootTotalBytes = root.TotalBytes;

        var categoryLookup = FileCategoryMap.BuildExtensionIdLookup(session.Extensions);
        var extCount = Math.Max(1, session.Extensions.Count);

        var catBytes = new long[9];
        var catCounts = new long[9];

        var extBytes = new long[extCount];
        var extCounts = new long[extCount];

        var modBucketBytes = new long[4];
        var modBucketCounts = new long[4];
        var accBucketBytes = new long[4];
        var accBucketCounts = new long[4];

        var threshold30Ticks = nowUtc.AddDays(-30).Ticks;
        var threshold90Ticks = nowUtc.AddDays(-90).Ticks;
        var threshold365Ticks = nowUtc.AddDays(-365).Ticks;

        var largeFileHeap = new PriorityQueue<(FolderNode Folder, FileRecord File, FileCategory Category), long>();
        var topFolderHeap = new PriorityQueue<FolderNode, long>();

        var stack = new Stack<FolderNode>();
        stack.Push(root);

        while (stack.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var folder = stack.Pop();

            // Consider immediate children of root (and distinct second-level folders if root has few children) for Top N folders
            if (folder.Parent is not null && folder.TotalBytes > 0)
            {
                if (ReferenceEquals(folder.Parent, root) || root.Subfolders.Count <= 3)
                {
                    if (topFolderHeap.Count < topFolderCount)
                    {
                        topFolderHeap.Enqueue(folder, folder.TotalBytes);
                    }
                    else if (topFolderHeap.TryPeek(out _, out var smallestFolderBytes) && folder.TotalBytes > smallestFolderBytes)
                    {
                        topFolderHeap.EnqueueDequeue(folder, folder.TotalBytes);
                    }
                }
            }

            var files = folder.Files;
            for (var i = 0; i < files.Count; i++)
            {
                var file = files[i];
                var size = file.SizeBytes;
                var extId = file.ExtensionId;

                var category = extId < categoryLookup.Length
                    ? categoryLookup[extId]
                    : FileCategory.SystemOther;

                var catIdx = (int)category;
                catBytes[catIdx] += size;
                catCounts[catIdx]++;

                if (extId < extCount)
                {
                    extBytes[extId] += size;
                    extCounts[extId]++;
                }
                else
                {
                    extBytes[0] += size;
                    extCounts[0]++;
                }

                var modBucket = (int)ClassifyAgeTicks(file.LastModifiedTicks, threshold30Ticks, threshold90Ticks, threshold365Ticks);
                modBucketBytes[modBucket] += size;
                modBucketCounts[modBucket]++;

                var accTicks = file.LastAccessedTicks > 0 ? file.LastAccessedTicks : file.LastModifiedTicks;
                var accBucket = (int)ClassifyAgeTicks(accTicks, threshold30Ticks, threshold90Ticks, threshold365Ticks);
                accBucketBytes[accBucket] += size;
                accBucketCounts[accBucket]++;

                if (size >= minLargeFileBytes)
                {
                    if (largeFileHeap.Count < maxLargeFiles)
                    {
                        largeFileHeap.Enqueue((folder, file, category), size);
                    }
                    else if (largeFileHeap.TryPeek(out _, out var smallestLarge) && size > smallestLarge)
                    {
                        largeFileHeap.EnqueueDequeue((folder, file, category), size);
                    }
                }
            }

            var subfolders = folder.Subfolders;
            for (var i = 0; i < subfolders.Count; i++)
            {
                stack.Push(subfolders[i]);
            }
        }

        // Build Category Usages
        var categorySummaries = new List<CategoryUsageSummary>(9);
        foreach (var cat in Enum.GetValues<FileCategory>())
        {
            var idx = (int)cat;
            var bytes = catBytes[idx];
            var count = catCounts[idx];
            var pct = rootTotalBytes > 0 ? (double)bytes / rootTotalBytes * 100.0 : 0.0;

            categorySummaries.Add(new CategoryUsageSummary(
                Category: cat,
                DisplayName: FileCategoryMap.GetDisplayName(cat),
                TotalBytes: bytes,
                FileCount: count,
                PercentageOfTotal: pct));
        }

        categorySummaries.Sort((a, b) => b.TotalBytes.CompareTo(a.TotalBytes));

        // Build Top Folders
        var topFolders = new List<FolderSizeSummary>(topFolderHeap.Count);
        while (topFolderHeap.Count > 0)
        {
            var node = topFolderHeap.Dequeue();
            var parentBytes = node.Parent?.TotalBytes ?? rootTotalBytes;
            var pctParent = parentBytes > 0 ? (double)node.TotalBytes / parentBytes * 100.0 : 0.0;
            var pctRoot = rootTotalBytes > 0 ? (double)node.TotalBytes / rootTotalBytes * 100.0 : 0.0;

            topFolders.Add(new FolderSizeSummary(
                FolderName: node.Name,
                FullPath: node.FullPath,
                TotalBytes: node.TotalBytes,
                OwnFilesBytes: node.OwnFilesBytes,
                TotalFileCount: node.TotalFileCount,
                PercentageOfParent: Math.Clamp(pctParent, 0.0, 100.0),
                PercentageOfRoot: Math.Clamp(pctRoot, 0.0, 100.0)));
        }

        topFolders.Reverse();

        // Build Largest Files
        var largestFiles = new List<LargeFileEntry>(largeFileHeap.Count);
        while (largeFileHeap.Count > 0)
        {
            var (folder, file, category) = largeFileHeap.Dequeue();
            largestFiles.Add(CreateLargeFileEntry(folder, file, category, nowUtc));
        }

        largestFiles.Reverse();

        // Build Age Buckets
        var ageBuckets = new List<AgeBucketSummary>(4)
        {
            CreateAgeBucket(FileAgeBucket.Under30Days, "< 30 days (Recent)", modBucketBytes, modBucketCounts, accBucketBytes, accBucketCounts, rootTotalBytes),
            CreateAgeBucket(FileAgeBucket.Days30To90, "30 – 90 days", modBucketBytes, modBucketCounts, accBucketBytes, accBucketCounts, rootTotalBytes),
            CreateAgeBucket(FileAgeBucket.Days90To365, "90 days – 1 year", modBucketBytes, modBucketCounts, accBucketBytes, accBucketCounts, rootTotalBytes),
            CreateAgeBucket(FileAgeBucket.Over1Year, "> 1 year (Stale)", modBucketBytes, modBucketCounts, accBucketBytes, accBucketCounts, rootTotalBytes)
        };

        // Build Top Extensions (top 25 by bytes)
        var extensionSummaries = new List<ExtensionUsageSummary>();
        for (ushort id = 0; id < extCount; id++)
        {
            if (extCounts[id] == 0)
            {
                continue;
            }

            var rawExt = session.Extensions.GetExtension(id);
            var displayExt = string.IsNullOrEmpty(rawExt) ? "(no ext)" : rawExt;
            var cat = id < categoryLookup.Length ? categoryLookup[id] : FileCategory.SystemOther;
            var bytes = extBytes[id];
            var pct = rootTotalBytes > 0 ? (double)bytes / rootTotalBytes * 100.0 : 0.0;

            extensionSummaries.Add(new ExtensionUsageSummary(
                Extension: displayExt,
                Category: cat,
                CategoryDisplayName: FileCategoryMap.GetDisplayName(cat),
                TotalBytes: bytes,
                FileCount: extCounts[id],
                PercentageOfTotal: pct));
        }

        var topExtensions = extensionSummaries
            .OrderByDescending(x => x.TotalBytes)
            .Take(25)
            .ToList();

        stopwatch.Stop();

        return new StorageAnalysisResult
        {
            ScanSessionId = session.Id,
            Drive = session.Drive,
            TotalScannedBytes = rootTotalBytes,
            TotalScannedFiles = session.FilesScanned,
            TotalScannedFolders = session.FoldersScanned,
            CategoryUsages = categorySummaries,
            TopFolders = topFolders,
            LargestFiles = largestFiles,
            AgeBuckets = ageBuckets,
            TopExtensions = topExtensions,
            AnalysisDuration = stopwatch.Elapsed
        };
    }

    private static FileAgeBucket ClassifyAgeTicks(
        long fileTicks,
        long threshold30Ticks,
        long threshold90Ticks,
        long threshold365Ticks)
    {
        if (fileTicks >= threshold30Ticks)
        {
            return FileAgeBucket.Under30Days;
        }

        if (fileTicks >= threshold90Ticks)
        {
            return FileAgeBucket.Days30To90;
        }

        if (fileTicks >= threshold365Ticks)
        {
            return FileAgeBucket.Days90To365;
        }

        return FileAgeBucket.Over1Year;
    }

    private static AgeBucketSummary CreateAgeBucket(
        FileAgeBucket bucket,
        string label,
        long[] modBytes,
        long[] modCounts,
        long[] accBytes,
        long[] accCounts,
        long totalBytes)
    {
        var idx = (int)bucket;
        var mBytes = modBytes[idx];
        var aBytes = accBytes[idx];
        var mPct = totalBytes > 0 ? (double)mBytes / totalBytes * 100.0 : 0.0;
        var aPct = totalBytes > 0 ? (double)aBytes / totalBytes * 100.0 : 0.0;

        return new AgeBucketSummary(
            Bucket: bucket,
            Label: label,
            ModifiedBytes: mBytes,
            ModifiedFileCount: modCounts[idx],
            ModifiedPercentage: mPct,
            AccessedBytes: aBytes,
            AccessedFileCount: accCounts[idx],
            AccessedPercentage: aPct);
    }

    private static LargeFileEntry CreateLargeFileEntry(
        FolderNode folder,
        in FileRecord file,
        FileCategory category,
        DateTime nowUtc)
    {
        var fullPath = Path.Combine(folder.FullPath, file.Name);
        var modUtc = file.LastModifiedUtc;
        var accUtc = file.LastAccessedTicks > 0 ? file.LastAccessedUtc : modUtc;
        var ageDays = Math.Max(0, (int)(nowUtc - modUtc).TotalDays);

        return new LargeFileEntry(
            Name: file.Name,
            FolderPath: folder.FullPath,
            FullPath: fullPath,
            SizeBytes: file.SizeBytes,
            Category: category,
            CategoryDisplayName: FileCategoryMap.GetDisplayName(category),
            LastModifiedUtc: modUtc,
            LastAccessedUtc: accUtc,
            AgeDays: ageDays,
            IsCloudPlaceholder: file.IsCloudPlaceholder);
    }
}

