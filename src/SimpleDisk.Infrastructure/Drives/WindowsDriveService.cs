using Microsoft.Extensions.Logging;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Core.Enums;
using SimpleDisk.Core.Models;

namespace SimpleDisk.Infrastructure.Drives;

/// <summary>
/// Detects Windows storage volumes, capabilities, and arrival/removal events.
/// </summary>
public sealed class WindowsDriveService : IDriveService, IDisposable
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(5000);
    private static readonly TimeSpan HotplugDebounceInterval = TimeSpan.FromMilliseconds(350);

    private readonly ILogger<WindowsDriveService> _logger;
    private readonly object _timerLock = new();
    private Timer? _pollTimer;
    private Timer? _hotplugDebounceTimer;
    private string _lastDriveSignature = string.Empty;
    private bool _disposed;

    public WindowsDriveService(ILogger<WindowsDriveService> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public event EventHandler? DrivesChanged;

    public Task<IReadOnlyList<DriveDescriptor>> GetDrivesAsync(
        bool includeNetworkDrives = false,
        CancellationToken cancellationToken = default)
    {
        return Task.Run<IReadOnlyList<DriveDescriptor>>(() =>
        {
            var result = new List<DriveDescriptor>();
            var drives = DriveInfo.GetDrives();

            foreach (var drive in drives)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (drive.DriveType is DriveType.NoRootDirectory or DriveType.Unknown or DriveType.Ram)
                {
                    continue;
                }

                if (drive.DriveType == DriveType.Network && !includeNetworkDrives)
                {
                    continue;
                }

                // Skip empty optical drives that have no media inserted
                if (drive.DriveType == DriveType.CDRom && !drive.IsReady)
                {
                    continue;
                }

                try
                {
                    var descriptor = ProbeDrive(drive);
                    if (descriptor.Kind == DriveKind.Network && !includeNetworkDrives)
                    {
                        continue;
                    }

                    result.Add(descriptor);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SystemException)
                {
                    _logger.LogWarning(ex, "Skipped drive {DriveRoot} due to probe error.", drive.Name);
                }
            }

            return result;
        }, cancellationToken);
    }

    public void StartWatching()
    {
        lock (_timerLock)
        {
            if (_disposed || _pollTimer is not null)
            {
                return;
            }

            _lastDriveSignature = ComputeDriveSignature();
            _pollTimer = new Timer(OnPollTimerTick, null, PollInterval, PollInterval);
            _logger.LogInformation("Started drive arrival/removal monitoring.");
        }
    }

    public void StopWatching()
    {
        lock (_timerLock)
        {
            _pollTimer?.Dispose();
            _pollTimer = null;
            _hotplugDebounceTimer?.Dispose();
            _hotplugDebounceTimer = null;
        }
    }

    public void NotifyTopologyChanged(char? affectedDriveLetter = null)
    {
        lock (_timerLock)
        {
            if (_disposed)
            {
                return;
            }

            _logger.LogDebug(
                "Received OS drive topology change notification (DriveLetter={DriveLetter}); scheduling debounced refresh.",
                affectedDriveLetter?.ToString() ?? "Any");

            if (_hotplugDebounceTimer is null)
            {
                _hotplugDebounceTimer = new Timer(
                    OnHotplugDebounceElapsed,
                    state: null,
                    dueTime: HotplugDebounceInterval,
                    period: Timeout.InfiniteTimeSpan);
            }
            else
            {
                _hotplugDebounceTimer.Change(HotplugDebounceInterval, Timeout.InfiniteTimeSpan);
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        StopWatching();
    }

    private void OnHotplugDebounceElapsed(object? state)
    {
        try
        {
            if (_disposed)
            {
                return;
            }

            _lastDriveSignature = ComputeDriveSignature();
            _logger.LogInformation("Processing debounced OS drive topology change notification.");
            DrivesChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogDebug(ex, "Transient error while handling hotplug drive change.");
        }
    }

    private void OnPollTimerTick(object? state)
    {
        try
        {
            var currentSignature = ComputeDriveSignature();
            if (!string.Equals(currentSignature, _lastDriveSignature, StringComparison.Ordinal))
            {
                _lastDriveSignature = currentSignature;
                _logger.LogInformation("Detected drive configuration change.");
                DrivesChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogDebug(ex, "Transient error while polling drive changes.");
        }
    }

    private static string ComputeDriveSignature()
    {
        var drives = DriveInfo.GetDrives();
        return string.Join(
            '|',
            drives.Select(d => $"{d.Name}:{d.DriveType}:{d.IsReady}"));
    }

    private static DriveDescriptor ProbeDrive(DriveInfo drive)
    {
        var rootPath = drive.RootDirectory.FullName;
        var volumeMeta = Win32VolumeInterop.ProbeVolume(rootPath);

        var isReady = drive.IsReady;
        var fallbackLabel = string.Empty;
        var fallbackFs = string.Empty;
        var totalBytes = 0L;
        var freeBytes = 0L;
        var hasRecycleBinOnDisk = false;

        if (isReady)
        {
            try
            {
                fallbackLabel = drive.VolumeLabel;
                fallbackFs = drive.DriveFormat;
                totalBytes = drive.TotalSize;
                freeBytes = drive.AvailableFreeSpace;
                hasRecycleBinOnDisk = Directory.Exists(Path.Combine(rootPath, "$Recycle.Bin"));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                isReady = false;
            }
        }

        var snapshot = new DriveCapabilityMapper.RawDriveSnapshot(
            RootPath: rootPath,
            DriveType: drive.DriveType,
            IsReady: isReady,
            FallbackLabel: fallbackLabel,
            FallbackFileSystem: fallbackFs,
            TotalBytes: totalBytes,
            FreeBytes: freeBytes,
            HasRecycleBinFolderOnDisk: hasRecycleBinOnDisk,
            VolumeMetadata: volumeMeta);

        return DriveCapabilityMapper.Map(snapshot);
    }
}

