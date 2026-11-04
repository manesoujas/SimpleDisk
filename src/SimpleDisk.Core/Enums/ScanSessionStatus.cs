namespace SimpleDisk.Core.Enums;

/// <summary>
/// Lifecycle status of a drive scan session.
/// </summary>
public enum ScanSessionStatus
{
    Pending = 0,
    Running = 1,
    Completed = 2,
    Cancelled = 3,
    DriveDisconnected = 4,
    Failed = 5
}

