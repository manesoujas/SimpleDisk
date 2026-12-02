using SimpleDisk.Core.Analysis;
using SimpleDisk.Core.Enums;
using SimpleDisk.Core.Models;

namespace SimpleDisk.Application.Abstractions;

/// <summary>
/// A single file matched by an instant in-memory search across a scanned volume.
/// </summary>
public sealed record FileSearchMatch(
    string FullPath,
    string FileName,
    string FolderPath,
    string Extension,
    long SizeBytes,
    DateTime LastModifiedUtc,
    FileCategory Category,
    bool IsProtected);

/// <summary>
/// Result payload returned by <see cref="IFileSearchService"/>.
/// </summary>
public sealed record FileSearchResult(
    string Query,
    IReadOnlyList<FileSearchMatch> Matches,
    long TotalMatchedCount,
    long TotalMatchedBytes,
    TimeSpan Duration,
    bool IsTruncated);

/// <summary>
/// Executes instant, read-only, zero-I/O file searches across the active in-memory <see cref="ScanSession"/>.
/// </summary>
public interface IFileSearchService
{
    Task<FileSearchResult> SearchAsync(
        ScanSession session,
        string rawQuery,
        FileSearchSortOrder sortOrder = FileSearchSortOrder.SizeDescending,
        int maxResults = 500,
        DateTimeOffset? referenceTimeUtc = null,
        CancellationToken cancellationToken = default);
}
