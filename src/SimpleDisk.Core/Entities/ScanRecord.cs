using SimpleDisk.Core.Enums;

namespace SimpleDisk.Core.Entities;

/// <summary>
/// Persisted summary of a completed or interrupted drive scan stored in SQLite.
/// Individual scanned files are never persisted as EF entities.
/// </summary>
public sealed class ScanRecord
{
    public Guid Id { get; set; }

    public string VolumeId { get; set; } = string.Empty;

    public string DriveLabel { get; set; } = string.Empty;

    public string RootPath { get; set; } = string.Empty;

    public string FileSystem { get; set; } = string.Empty;

    public DateTimeOffset StartedAtUtc { get; set; }

    public long DurationMs { get; set; }

    public long TotalFiles { get; set; }

    public long TotalFolders { get; set; }

    public long TotalBytes { get; set; }

    public long UsedBytesAtScan { get; set; }

    public long FreeBytesAtScan { get; set; }

    public ScanSessionStatus Status { get; set; }

    public int ErrorCount { get; set; }
}

