using SimpleDisk.Application.Models;
using SimpleDisk.Core.Models;

namespace SimpleDisk.Application.Abstractions;

/// <summary>
/// Coordinates read-only drive scanning into a compact in-memory folder/file index.
/// </summary>
public interface IScanService
{
    /// <summary>
    /// Gets the most recently completed or interrupted scan session, if any.
    /// </summary>
    ScanSession? LatestSession { get; }

    /// <summary>
    /// Gets whether a scan is currently running.
    /// </summary>
    bool IsScanning { get; }

    /// <summary>
    /// Raised when a scan finishes, is cancelled, or stops due to drive disconnection.
    /// </summary>
    event EventHandler<ScanSession>? ScanCompleted;

    /// <summary>
    /// Starts an asynchronous read-only scan of the specified drive.
    /// </summary>
    Task<ScanSession> StartScanAsync(
        DriveDescriptor drive,
        IProgress<ScanProgressDto>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Requests cancellation of the active scan, if one is running.
    /// </summary>
    void CancelCurrentScan();
}

