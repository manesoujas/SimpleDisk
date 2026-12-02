using SimpleDisk.Core.Cleanup;

namespace SimpleDisk.Core.Entities;

/// <summary>
/// Persisted record of a file moved to a drive's local .SimpleDisk_Quarantine folder.
/// </summary>
public sealed class QuarantineItem
{
    public Guid Id { get; set; }

    public Guid OperationId { get; set; }

    public string OriginalPath { get; set; } = string.Empty;

    public string QuarantinePath { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    public string VolumeId { get; set; } = string.Empty;

    public string DriveRootPath { get; set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; set; }

    public string RuleId { get; set; } = string.Empty;

    public string Reason { get; set; } = string.Empty;

    public QuarantineItemStatus Status { get; set; } = QuarantineItemStatus.Quarantined;
}

/// <summary>
/// Persisted audit record of a completed cleanup or dry-run operation.
/// </summary>
public sealed class CleanupOperationRecord
{
    public Guid Id { get; set; }

    public DateTimeOffset ExecutedAtUtc { get; set; }

    public string VolumeId { get; set; } = string.Empty;

    public string DriveLabel { get; set; } = string.Empty;

    public string RootPath { get; set; } = string.Empty;

    public int SucceededCount { get; set; }

    public int SkippedCount { get; set; }

    public int FailedCount { get; set; }

    public long BytesReclaimed { get; set; }

    public CleanupActionType PrimaryMode { get; set; }

    public bool IsDryRun { get; set; }
}

/// <summary>
/// Compact folder and category snapshot stored per scan for Phase 7 scan comparison and trends.
/// </summary>
public sealed class ScanSnapshotRecord
{
    public Guid ScanId { get; set; }

    public string VolumeId { get; set; } = string.Empty;

    public DateTimeOffset CapturedAtUtc { get; set; }

    public long TotalScannedBytes { get; set; }

    /// <summary>
    /// Compact serialized summary of top folders ("FolderPath|TotalBytes;...").
    /// </summary>
    public string TopFoldersPayload { get; set; } = string.Empty;

    /// <summary>
    /// Compact serialized summary of category totals ("CategoryName|TotalBytes;...").
    /// </summary>
    public string CategoryTotalsPayload { get; set; } = string.Empty;
}

