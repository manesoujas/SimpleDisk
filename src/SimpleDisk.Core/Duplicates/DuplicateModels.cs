using SimpleDisk.Core.Enums;

namespace SimpleDisk.Core.Duplicates;

public enum DuplicateScanStage
{
    CandidateFilter = 0,
    SizeGrouping = 1,
    HardLinkFilter = 2,
    PartialHashing = 3,
    FullSha256Hashing = 4,
    ByteComparisonSafeguard = 5,
    Completed = 6
}

public sealed record DuplicateFileCandidate(
    string FullPath,
    string Name,
    string FolderPath,
    long SizeBytes,
    DateTime LastModifiedUtc,
    FileCategory Category,
    ulong HardLinkFileId,
    uint HardLinkCount,
    bool IsSuggestedKeeper,
    string KeeperReason);

public sealed class DuplicateGroup
{
    public required string GroupId { get; init; }

    public required string HashHex { get; init; }

    public required long FileSizeBytes { get; init; }

    public required IReadOnlyList<DuplicateFileCandidate> Files { get; init; }

    public required DuplicateFileCandidate SuggestedKeeper { get; init; }

    public long WastedBytes => FileSizeBytes * Math.Max(0, Files.Count - 1);
}

public sealed record DuplicateScanOptions(
    long MinFileSizeBytes = 100 * 1024,
    FileCategory? CategoryFilter = null,
    bool VerifyFirstMatchByteByByte = false,
    bool UseHashCache = true);

public sealed record DuplicateScanProgressDto(
    DuplicateScanStage Stage,
    string StageName,
    long FilesProcessed,
    long TotalCandidates,
    long BytesHashed,
    TimeSpan Elapsed);

public sealed class DuplicateScanResult
{
    public required Guid ScanSessionId { get; init; }

    public required IReadOnlyList<DuplicateGroup> Groups { get; init; }

    public required long TotalDuplicateFiles { get; init; }

    public required long TotalReclaimableBytes { get; init; }

    public required int InitialCandidatesCount { get; init; }

    public required int SizeMatchedCount { get; init; }

    public required int HardLinksCollapsedCount { get; init; }

    public required int PartialHashMatchedCount { get; init; }

    public required int FullHashMatchedCount { get; init; }

    public required int CacheHitsCount { get; init; }

    public required TimeSpan Duration { get; init; }
}

