using SimpleDisk.Core.Enums;
using SimpleDisk.Core.Models;

namespace SimpleDisk.Core.Analysis;

public sealed record CategoryUsageSummary(
    FileCategory Category,
    string DisplayName,
    long TotalBytes,
    long FileCount,
    double PercentageOfTotal);

public sealed record FolderSizeSummary(
    string FolderName,
    string FullPath,
    long TotalBytes,
    long OwnFilesBytes,
    long TotalFileCount,
    double PercentageOfParent,
    double PercentageOfRoot);

public sealed record LargeFileEntry(
    string Name,
    string FolderPath,
    string FullPath,
    long SizeBytes,
    FileCategory Category,
    string CategoryDisplayName,
    DateTime LastModifiedUtc,
    DateTime LastAccessedUtc,
    int AgeDays,
    bool IsCloudPlaceholder);

public sealed record AgeBucketSummary(
    FileAgeBucket Bucket,
    string Label,
    long ModifiedBytes,
    long ModifiedFileCount,
    double ModifiedPercentage,
    long AccessedBytes,
    long AccessedFileCount,
    double AccessedPercentage);

public sealed record ExtensionUsageSummary(
    string Extension,
    FileCategory Category,
    string CategoryDisplayName,
    long TotalBytes,
    long FileCount,
    double PercentageOfTotal);

/// <summary>
/// Complete storage analysis result computed from a <see cref="ScanSession"/>.
/// </summary>
public sealed class StorageAnalysisResult
{
    public const string DefaultLastAccessedNote =
        "Note: Windows NTFS and exFAT often disable or defer Last Accessed timestamp updates (NtfsDisableLastAccessUpdate) for performance. Last Modified age is more reliable.";

    public required Guid ScanSessionId { get; init; }

    public required DriveDescriptor Drive { get; init; }

    public required long TotalScannedBytes { get; init; }

    public required long TotalScannedFiles { get; init; }

    public required long TotalScannedFolders { get; init; }

    public required IReadOnlyList<CategoryUsageSummary> CategoryUsages { get; init; }

    public required IReadOnlyList<FolderSizeSummary> TopFolders { get; init; }

    public required IReadOnlyList<LargeFileEntry> LargestFiles { get; init; }

    public required IReadOnlyList<AgeBucketSummary> AgeBuckets { get; init; }

    public required IReadOnlyList<ExtensionUsageSummary> TopExtensions { get; init; }

    public required TimeSpan AnalysisDuration { get; init; }

    public string LastAccessedReliabilityNote { get; init; } = DefaultLastAccessedNote;
}

