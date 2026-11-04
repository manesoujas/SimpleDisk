using SimpleDisk.Core.Enums;
using SimpleDisk.Core.Indexing;

namespace SimpleDisk.Core.Models;

/// <summary>
/// Holds the state, metrics, and in-memory folder index of a drive scan.
/// </summary>
public sealed class ScanSession
{
    public ScanSession(
        Guid id,
        DriveDescriptor drive,
        DateTimeOffset startedAtUtc,
        FolderNode rootNode,
        ExtensionTable extensions)
    {
        ArgumentNullException.ThrowIfNull(drive);
        ArgumentNullException.ThrowIfNull(rootNode);
        ArgumentNullException.ThrowIfNull(extensions);

        Id = id;
        Drive = drive;
        StartedAtUtc = startedAtUtc;
        RootNode = rootNode;
        Extensions = extensions;
        Status = ScanSessionStatus.Running;
    }

    public Guid Id { get; }

    public DriveDescriptor Drive { get; }

    public DateTimeOffset StartedAtUtc { get; }

    public DateTimeOffset? EndedAtUtc { get; private set; }

    public ScanSessionStatus Status { get; private set; }

    public long FilesScanned => RootNode.TotalFileCount;

    public long FoldersScanned => RootNode.TotalFolderCount + 1;

    public long TotalBytesScanned => RootNode.TotalBytes;

    public FolderNode RootNode { get; }

    public ExtensionTable Extensions { get; }

    public IReadOnlyList<ScanErrorEntry> Errors { get; private set; } = [];

    public bool IsPartial => Status is ScanSessionStatus.Cancelled or ScanSessionStatus.DriveDisconnected;

    public TimeSpan Duration => (EndedAtUtc ?? DateTimeOffset.UtcNow) - StartedAtUtc;

    public void Complete(ScanSessionStatus finalStatus, IReadOnlyList<ScanErrorEntry> errors, DateTimeOffset endedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(errors);

        RootNode.RecalculateAggregatesBottomUp();
        Status = finalStatus;
        Errors = errors;
        EndedAtUtc = endedAtUtc;
    }
}

