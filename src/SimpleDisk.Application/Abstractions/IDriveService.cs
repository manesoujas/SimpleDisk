using SimpleDisk.Core.Models;

namespace SimpleDisk.Application.Abstractions;

/// <summary>
/// Detects connected storage volumes and monitors drive arrival/removal events.
/// </summary>
public interface IDriveService
{
    /// <summary>
    /// Raised when a drive is connected, disconnected, or changes ready state.
    /// </summary>
    event EventHandler? DrivesChanged;

    /// <summary>
    /// Lists all currently connected drives, optionally including network volumes.
    /// </summary>
    Task<IReadOnlyList<DriveDescriptor>> GetDrivesAsync(
        bool includeNetworkDrives = false,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Starts monitoring for drive arrival and removal events.
    /// </summary>
    void StartWatching();

    /// <summary>
    /// Stops monitoring for drive arrival and removal events.
    /// </summary>
    void StopWatching();

    /// <summary>
    /// Signals an OS-level volume arrival or removal notification (such as WM_DEVICECHANGE)
    /// so connected drives can refresh immediately with debouncing.
    /// </summary>
    void NotifyTopologyChanged(char? affectedDriveLetter = null);
}

