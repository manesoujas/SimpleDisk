namespace SimpleDisk.Core.Insights;

/// <summary>
/// Explainable storage insight card shown on the Dashboard.
/// </summary>
public sealed record StorageInsight(
    string Id,
    string Title,
    string Summary,
    string WhyExplanation,
    string SeverityBadge);

/// <summary>
/// Transparent, non-black-box storage health breakdown (0-100 score).
/// </summary>
public sealed record StorageHealthReport(
    int OverallScore,
    string GradeLabel,
    int FreeSpaceComponentScore,
    int JunkRatioComponentScore,
    int DuplicateWasteComponentScore,
    string FormulaExplanation);

/// <summary>
/// Difference between two scans of the same drive.
/// </summary>
public sealed record ScanComparisonDiffItem(
    string Name,
    long EarlierBytes,
    long LaterBytes,
    long DeltaBytes);

public sealed record ScanComparisonReport(
    Guid EarlierScanId,
    Guid LaterScanId,
    DateTimeOffset EarlierDateUtc,
    DateTimeOffset LaterDateUtc,
    long TotalBytesDelta,
    IReadOnlyList<ScanComparisonDiffItem> FolderDeltas,
    IReadOnlyList<ScanComparisonDiffItem> CategoryDeltas);

