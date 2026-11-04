using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Application.Models;
using SimpleDisk.Core.Enums;
using SimpleDisk.Core.Formatting;
using SimpleDisk.Core.Models;

namespace SimpleDisk.Presentation.ViewModels;

/// <summary>
/// ViewModel for the Dashboard page with live drive detection, read-only scanning, and scan history summary.
/// </summary>
public sealed partial class DashboardViewModel : PageViewModelBase
{
    private readonly INavigationService _navigationService;
    private readonly IDriveService _driveService;
    private readonly IScanService _scanService;
    private readonly IStorageAnalyzer _storageAnalyzer;
    private readonly IScanHistoryStore _scanHistoryStore;
    private readonly ISettingsService _settingsService;

    [ObservableProperty]
    private bool _isScanning;

    [ObservableProperty]
    private bool _hasScanBanner;

    [ObservableProperty]
    private bool _isPartialScanBanner;

    [ObservableProperty]
    private string _scanStatusTitle = string.Empty;

    [ObservableProperty]
    private string _scanStatusSubtitle = string.Empty;

    [ObservableProperty]
    private string _scanCurrentFolder = string.Empty;

    [ObservableProperty]
    private string _scanCountersText = string.Empty;

    [ObservableProperty]
    private string _scanElapsedText = string.Empty;

    [ObservableProperty]
    private string _scanErrorsText = string.Empty;

    public DashboardViewModel(
        INavigationService navigationService,
        IDriveService driveService,
        IScanService scanService,
        IStorageAnalyzer storageAnalyzer,
        IScanHistoryStore scanHistoryStore,
        ISettingsService settingsService)
        : base(
            pageKey: AppPage.Dashboard,
            title: "Dashboard",
            description: "Select a drive below to run a fast, read-only storage scan. SimpleDisk never modifies files during scanning.",
            emptyStateTitle: "Safe Read-Only Storage Scanner",
            emptyStateMessage: "Click 'Scan Drive' on any volume card above or use 'Scan Folder / Sandbox...' to inspect a specific directory tree.",
            emptyStateHint: "Plug or unplug a USB drive at any time — the drive list updates automatically.")
    {
        _navigationService = navigationService ?? throw new ArgumentNullException(nameof(navigationService));
        _driveService = driveService ?? throw new ArgumentNullException(nameof(driveService));
        _scanService = scanService ?? throw new ArgumentNullException(nameof(scanService));
        _storageAnalyzer = storageAnalyzer ?? throw new ArgumentNullException(nameof(storageAnalyzer));
        _scanHistoryStore = scanHistoryStore ?? throw new ArgumentNullException(nameof(scanHistoryStore));
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));

        Drives = [];
        SummaryCards =
        [
            new DashboardMetricCard("Total Space", "0 B", "Detecting volumes...", "Local"),
            new DashboardMetricCard("Used Space", "0 B", "Detecting volumes...", "Local"),
            new DashboardMetricCard("Detected Volumes", "0", "Monitoring USB & fixed drives", "Active"),
            new DashboardMetricCard("Last Scan", "Never", "No scans recorded yet", "History")
        ];

        _driveService.DrivesChanged += OnDrivesChanged;
        _driveService.StartWatching();
    }

    public ObservableCollection<DriveCardViewModel> Drives { get; }

    public ObservableCollection<DashboardMetricCard> SummaryCards { get; }

    [RelayCommand]
    public async Task RefreshDashboardAsync()
    {
        var settings = await _settingsService.GetSettingsAsync().ConfigureAwait(true);
        var detectedDrives = await _driveService.GetDrivesAsync(settings.IncludeNetworkDrives).ConfigureAwait(true);
        var latestScan = await _scanHistoryStore.GetLatestScanAsync().ConfigureAwait(true);

        Drives.Clear();
        foreach (var drive in detectedDrives)
        {
            Drives.Add(new DriveCardViewModel(drive));
        }

        var totalBytes = detectedDrives.Sum(d => d.TotalBytes);
        var usedBytes = detectedDrives.Sum(d => d.UsedBytes);
        var freeBytes = detectedDrives.Sum(d => d.FreeBytes);
        var usedPct = totalBytes > 0 ? (double)usedBytes / totalBytes * 100.0 : 0.0;

        SummaryCards[0] = new DashboardMetricCard(
            Label: "Total Space",
            Value: ByteSizeFormatter.Format(totalBytes),
            Subtitle: $"Across {detectedDrives.Count} connected volume(s)",
            StatusTag: "Live");

        SummaryCards[1] = new DashboardMetricCard(
            Label: "Used Space",
            Value: ByteSizeFormatter.Format(usedBytes),
            Subtitle: $"{usedPct:F1}% used • {ByteSizeFormatter.Format(freeBytes)} free",
            StatusTag: "Live");

        var removableCount = detectedDrives.Count(d => d.Kind is DriveKind.Removable or DriveKind.External);
        var analysis = _storageAnalyzer.LatestAnalysis;
        if (analysis is not null)
        {
            var topCat = analysis.CategoryUsages.Count > 0 ? analysis.CategoryUsages[0] : null;
            var topFolder = analysis.TopFolders.Count > 0 ? analysis.TopFolders[0] : null;
            var topFile = analysis.LargestFiles.Count > 0 ? analysis.LargestFiles[0] : null;

            SummaryCards[1] = new DashboardMetricCard(
                Label: "Top Category",
                Value: topCat is not null ? topCat.DisplayName : "None",
                Subtitle: topCat is not null
                    ? $"{ByteSizeFormatter.Format(topCat.TotalBytes)} ({topCat.PercentageOfTotal:F1}% of scan)"
                    : "Scan analyzed",
                StatusTag: "Category");

            SummaryCards[2] = new DashboardMetricCard(
                Label: "Largest Folder & File",
                Value: topFolder is not null ? topFolder.FolderName : "Root",
                Subtitle: topFile is not null
                    ? $"Folder: {ByteSizeFormatter.Format(topFolder?.TotalBytes ?? 0)} • Largest file: {topFile.Name} ({ByteSizeFormatter.Format(topFile.SizeBytes)})"
                    : "No files in scan",
                StatusTag: "Insight");
        }
        else
        {
            SummaryCards[2] = new DashboardMetricCard(
                Label: "Connected Drives",
                Value: detectedDrives.Count.ToString(CultureInfo.InvariantCulture),
                Subtitle: removableCount > 0
                    ? $"{removableCount} removable/external volume(s) ready"
                    : "Internal volumes ready • USB hot-plug active",
                StatusTag: "Ready");
        }

        if (latestScan is null)
        {
            SummaryCards[3] = new DashboardMetricCard(
                Label: "Last Scan",
                Value: "Never",
                Subtitle: "Select a drive below to start your first scan",
                StatusTag: "Pending");
        }
        else
        {
            var statusTag = latestScan.Status switch
            {
                ScanSessionStatus.Completed => "Completed",
                ScanSessionStatus.DriveDisconnected => "Disconnected",
                ScanSessionStatus.Cancelled => "Cancelled",
                _ => latestScan.Status.ToString()
            };

            SummaryCards[3] = new DashboardMetricCard(
                Label: "Last Scan",
                Value: $"{latestScan.TotalFiles:N0} files",
                Subtitle: $"{latestScan.RootPath} • {ByteSizeFormatter.Format(latestScan.TotalBytes)} • {latestScan.StartedAtUtc.ToLocalTime():HH:mm:ss}",
                StatusTag: statusTag);
        }
    }

    [RelayCommand]
    public async Task ScanDriveAsync(DriveCardViewModel? driveCard)
    {
        if (driveCard is null || IsScanning || !driveCard.CanScan)
        {
            return;
        }

        await ExecuteScanAsync(driveCard.Drive).ConfigureAwait(true);
    }

    [RelayCommand]
    public async Task ScanFolderAsync()
    {
        if (IsScanning)
        {
            return;
        }

        var dialog = new OpenFolderDialog
        {
            Title = "Select a folder or test sandbox directory to scan (Read-Only)"
        };

        if (dialog.ShowDialog() != true || string.IsNullOrWhiteSpace(dialog.FolderName))
        {
            return;
        }

        var folderPath = dialog.FolderName;
        var rootDir = Path.GetPathRoot(folderPath) ?? folderPath;
        long totalBytes = 0;
        long freeBytes = 0;
        var fileSystem = "NTFS";

        try
        {
            var driveInfo = new DriveInfo(rootDir);
            if (driveInfo.IsReady)
            {
                totalBytes = driveInfo.TotalSize;
                freeBytes = driveInfo.AvailableFreeSpace;
                fileSystem = driveInfo.DriveFormat;
            }
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            // Fallback for custom paths
        }

        var folderDescriptor = new DriveDescriptor
        {
            VolumeId = $"FOLDER-{ Path.GetFileName(folderPath.TrimEnd('\\', '/')) }",
            Label = Path.GetFileName(folderPath.TrimEnd('\\', '/')),
            RootPath = folderPath,
            FileSystem = fileSystem,
            TotalBytes = totalBytes,
            FreeBytes = freeBytes,
            Kind = DriveKind.Internal,
            IsWritable = true,
            IsReadOnly = false,
            IsLocked = false,
            HasRecycleBin = true,
            SupportsHardLinks = true
        };

        await ExecuteScanAsync(folderDescriptor).ConfigureAwait(true);
    }

    [RelayCommand]
    private void CancelScan()
    {
        if (IsScanning)
        {
            ScanStatusSubtitle = "Cancelling scan and preserving partial results...";
            _scanService.CancelCurrentScan();
        }
    }

    [RelayCommand]
    private void OpenSettings()
    {
        _navigationService.NavigateTo(AppPage.Settings);
    }

    [RelayCommand]
    private void OpenScanHistory()
    {
        _navigationService.NavigateTo(AppPage.ScanHistory);
    }

    private async Task ExecuteScanAsync(DriveDescriptor targetDrive)
    {
        IsScanning = true;
        HasScanBanner = true;
        IsPartialScanBanner = false;
        ScanStatusTitle = $"Scanning {targetDrive.DisplayName}...";
        ScanStatusSubtitle = "Read-only indexing in progress • Reparse points & cloud placeholders skipped";
        ScanCurrentFolder = targetDrive.RootPath;
        ScanCountersText = "0 files • 0 folders • 0 B";
        ScanElapsedText = "Elapsed: 0.0 s";
        ScanErrorsText = "0 skipped/errors";

        var progress = new Progress<ScanProgressDto>(UpdateProgressOnUi);

        try
        {
            var session = await _scanService.StartScanAsync(targetDrive, progress).ConfigureAwait(true);
            _ = await _storageAnalyzer.AnalyzeAsync(session).ConfigureAwait(true);
            ApplyCompletedSessionBanner(session);
        }
        finally
        {
            IsScanning = false;
            await RefreshDashboardAsync().ConfigureAwait(true);
        }
    }

    private void UpdateProgressOnUi(ScanProgressDto dto)
    {
        ScanCountersText = $"{dto.FilesScanned:N0} files • {dto.FoldersScanned:N0} folders • {ByteSizeFormatter.Format(dto.BytesSeen)}";
        ScanCurrentFolder = dto.CurrentFolder;
        ScanElapsedText = $"Elapsed: {dto.Elapsed.TotalSeconds:F1} s";
        ScanErrorsText = dto.ErrorsCount == 0
            ? "0 errors"
            : $"{dto.ErrorsCount:N0} inaccessible/skipped";
    }

    private void ApplyCompletedSessionBanner(ScanSession session)
    {
        IsPartialScanBanner = session.IsPartial;
        ScanCountersText = $"{session.FilesScanned:N0} files • {session.FoldersScanned:N0} folders • {ByteSizeFormatter.Format(session.TotalBytesScanned)}";
        ScanCurrentFolder = session.Drive.RootPath;
        ScanElapsedText = $"Completed in {session.Duration.TotalSeconds:F2} s";
        ScanErrorsText = session.Errors.Count == 0
            ? "0 errors"
            : $"{session.Errors.Count:N0} inaccessible/skipped";

        switch (session.Status)
        {
            case ScanSessionStatus.Completed:
                ScanStatusTitle = $"Scan Completed — {session.Drive.DisplayName}";
                ScanStatusSubtitle = "All accessible folders indexed and aggregated bottom-up.";
                break;
            case ScanSessionStatus.DriveDisconnected:
                ScanStatusTitle = $"Drive Disconnected — {session.Drive.DisplayName} (Partial Results)";
                ScanStatusSubtitle = "The volume was unplugged or became unavailable mid-scan. Partial results are preserved below.";
                break;
            case ScanSessionStatus.Cancelled:
                ScanStatusTitle = $"Scan Cancelled — {session.Drive.DisplayName} (Partial Results)";
                ScanStatusSubtitle = "Scan stopped by user request. Partial results indexed so far are preserved.";
                break;
            default:
                ScanStatusTitle = $"Scan Stopped ({session.Status}) — {session.Drive.DisplayName}";
                ScanStatusSubtitle = "See error count for details.";
                break;
        }
    }

    private void OnDrivesChanged(object? sender, EventArgs e)
    {
        var app = System.Windows.Application.Current;
        if (app?.Dispatcher is not null)
        {
            _ = app.Dispatcher.InvokeAsync(async () => await RefreshDashboardAsync().ConfigureAwait(true));
        }
    }
}
