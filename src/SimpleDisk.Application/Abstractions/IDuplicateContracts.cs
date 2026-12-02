using SimpleDisk.Core.Duplicates;
using SimpleDisk.Core.Models;

namespace SimpleDisk.Application.Abstractions;

public sealed record CachedFileHashEntry(
    string RelativePath,
    long SizeBytes,
    long LastModifiedTicks,
    string HashHex);

/// <summary>
/// Bulk SQLite cache for full SHA-256 file hashes keyed by (VolumeId, RelativePath, SizeBytes, LastModifiedTicks).
/// </summary>
public interface IHashCacheStore
{
    Task<IReadOnlyDictionary<string, CachedFileHashEntry>> GetVolumeCacheAsync(
        string volumeId,
        CancellationToken cancellationToken = default);

    Task UpsertVolumeHashesAsync(
        string volumeId,
        IReadOnlyList<CachedFileHashEntry> entries,
        CancellationToken cancellationToken = default);

    Task PurgeCacheAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Staged exact duplicate file detector.
/// </summary>
public interface IDuplicateDetector
{
    DuplicateScanResult? LatestResult { get; }

    bool IsScanning { get; }

    event EventHandler<DuplicateScanResult>? DuplicateScanCompleted;

    Task<DuplicateScanResult> FindDuplicatesAsync(
        ScanSession session,
        DuplicateScanOptions options,
        IProgress<DuplicateScanProgressDto>? progress = null,
        CancellationToken cancellationToken = default);

    void CancelCurrentScan();
}

