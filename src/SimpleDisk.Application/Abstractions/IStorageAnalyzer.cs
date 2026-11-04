using SimpleDisk.Core.Analysis;
using SimpleDisk.Core.Enums;
using SimpleDisk.Core.Models;

namespace SimpleDisk.Application.Abstractions;

/// <summary>
/// Analyzes an in-memory <see cref="ScanSession"/> index to produce category breakdowns,
/// top folders, large files, age buckets, and extension statistics.
/// </summary>
public interface IStorageAnalyzer
{
    StorageAnalysisResult? LatestAnalysis { get; }

    event EventHandler<StorageAnalysisResult>? AnalysisCompleted;

    Task<StorageAnalysisResult> AnalyzeAsync(
        ScanSession session,
        int topFolderCount = 12,
        long minLargeFileBytes = 0,
        int maxLargeFiles = 2500,
        DateTimeOffset? referenceTimeUtc = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LargeFileEntry>> QueryLargeFilesAsync(
        ScanSession session,
        long minSizeBytes,
        FileCategory? categoryFilter = null,
        string? searchQuery = null,
        int maxResults = 5000,
        DateTimeOffset? referenceTimeUtc = null,
        CancellationToken cancellationToken = default);
}

