using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Application.Models;
using SimpleDisk.Core.Entities;
using SimpleDisk.Infrastructure.Persistence;

namespace SimpleDisk.Presentation.ViewModels;

/// <summary>
/// ViewModel for the Settings, Privacy, Data Controls, and Diagnostics page.
/// </summary>
public sealed partial class SettingsViewModel : PageViewModelBase
{
    private readonly ISettingsService _settingsService;
    private readonly IHashCacheStore _hashCacheStore;
    private readonly IQuarantineStore _quarantineStore;
    private readonly ILogger<SettingsViewModel> _logger;

    [ObservableProperty]
    private string _theme = AppSettings.LockedThemeName;

    [ObservableProperty]
    private bool _includeNetworkDrives;

    [ObservableProperty]
    private int _largeFileThresholdMb = AppSettings.DefaultLargeFileThresholdMb;

    [ObservableProperty]
    private int _duplicateMinSizeKb = AppSettings.DefaultDuplicateMinSizeKb;

    [ObservableProperty]
    private bool _alwaysPreviewDryRunFirst = true;

    [ObservableProperty]
    private bool _allowPermanentDelete;

    [ObservableProperty]
    private bool _anonymizeExportedPaths = true;

    [ObservableProperty]
    private string _excludedPathsDelimited = string.Empty;

    [ObservableProperty]
    private string _statusMessage = "Settings are stored locally in %LocalAppData%\\SimpleDisk\\simpledisk.db.";

    public SettingsViewModel(
        ISettingsService settingsService,
        IHashCacheStore hashCacheStore,
        IQuarantineStore quarantineStore,
        ILogger<SettingsViewModel> logger)
        : base(
            pageKey: AppPage.Settings,
            title: "Settings",
            description: "Configure scan preferences, duplicate thresholds, cleanup safety rules, privacy controls, and local diagnostics.",
            emptyStateTitle: "100% Local Privacy & Safety Architecture",
            emptyStateMessage: "SimpleDisk operates 100% locally on your PC. Zero telemetry, zero network calls, and zero file contents ever leave your machine.",
            emptyStateHint: "SimpleDisk v1.0.0 • .NET 10 LTS • Single Cleanup Choke-Point Enabled")
    {
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _hashCacheStore = hashCacheStore ?? throw new ArgumentNullException(nameof(hashCacheStore));
        _quarantineStore = quarantineStore ?? throw new ArgumentNullException(nameof(quarantineStore));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public IReadOnlyList<int> ThresholdPresetsMb { get; } = [100, 250, 500, 1024, 2048];

    public IReadOnlyList<int> DuplicateMinSizePresetsKb { get; } = [1, 50, 100, 512, 1024, 10240];

    public string AppVersionText { get; } = "SimpleDisk v1.0.0 (.NET 10.0 LTS)";

    [RelayCommand]
    public async Task LoadAsync()
    {
        var current = await _settingsService.GetSettingsAsync().ConfigureAwait(true);
        Theme = current.Theme;
        IncludeNetworkDrives = current.IncludeNetworkDrives;
        LargeFileThresholdMb = current.LargeFileThresholdMb;
        DuplicateMinSizeKb = current.DuplicateMinSizeKb;
        AlwaysPreviewDryRunFirst = current.AlwaysPreviewDryRunFirst;
        AllowPermanentDelete = current.AllowPermanentDelete;
        AnonymizeExportedPaths = current.AnonymizeExportedPaths;
        ExcludedPathsDelimited = current.ExcludedPathsDelimited;
    }

    [RelayCommand]
    public async Task SaveAsync()
    {
        var current = await _settingsService.GetSettingsAsync().ConfigureAwait(true);
        current.Theme = AppSettings.LockedThemeName;
        current.IncludeNetworkDrives = IncludeNetworkDrives;
        current.LargeFileThresholdMb = LargeFileThresholdMb;
        current.DuplicateMinSizeKb = DuplicateMinSizeKb;
        current.AlwaysPreviewDryRunFirst = AlwaysPreviewDryRunFirst;
        current.AllowPermanentDelete = AllowPermanentDelete;
        current.AnonymizeExportedPaths = AnonymizeExportedPaths;
        current.ExcludedPathsDelimited = ExcludedPathsDelimited ?? string.Empty;

        await _settingsService.SaveSettingsAsync(current).ConfigureAwait(true);

        Theme = current.Theme;
        LargeFileThresholdMb = current.LargeFileThresholdMb;
        DuplicateMinSizeKb = current.DuplicateMinSizeKb;
        StatusMessage = $"Settings saved at {DateTime.Now:HH:mm:ss}.";
    }

    [RelayCommand]
    public async Task ResetDefaultsAsync()
    {
        IncludeNetworkDrives = false;
        LargeFileThresholdMb = AppSettings.DefaultLargeFileThresholdMb;
        DuplicateMinSizeKb = AppSettings.DefaultDuplicateMinSizeKb;
        AlwaysPreviewDryRunFirst = true;
        AllowPermanentDelete = false;
        AnonymizeExportedPaths = true;
        ExcludedPathsDelimited = string.Empty;
        Theme = AppSettings.LockedThemeName;

        // Also reset rule exclusions to ensure a full rule reset
        var current = await _settingsService.GetSettingsAsync().ConfigureAwait(true);
        current.DisabledRuleIdsDelimited = string.Empty;
        current.ExcludedPathsDelimited = string.Empty;
        await _settingsService.SaveSettingsAsync(current).ConfigureAwait(true);

        await SaveAsync().ConfigureAwait(true);
        StatusMessage = "Settings reset to safe defaults and saved.";
    }

    [RelayCommand]
    public async Task PurgeHashCacheAsync()
    {
        await _hashCacheStore.PurgeCacheAsync().ConfigureAwait(true);
        StatusMessage = "Purged SQLite SHA-256 duplicate hash cache.";
    }

    [RelayCommand]
    public async Task DeleteAllUserDataAsync()
    {
        await _quarantineStore.ClearAllHistoryAndSettingsAsync().ConfigureAwait(true);
        await LoadAsync().ConfigureAwait(true);
        StatusMessage = "Cleared all local scan history, snapshots, hash cache, cleanup logs, and reset settings.";
    }

    [RelayCommand]
    private void CopyDiagnosticInfo()
    {
        var sb = new StringBuilder();
        sb.AppendLine("SimpleDisk Diagnostic Summary");
        sb.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"Version: {AppVersionText}");
        sb.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"OS: {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})");
        sb.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"Runtime: {RuntimeInformation.FrameworkDescription}");
        sb.AppendLine("AppData Root: %LOCALAPPDATA%\\SimpleDisk");
        sb.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"AlwaysPreviewDryRunFirst: {AlwaysPreviewDryRunFirst}");
        sb.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"AllowPermanentDelete: {AllowPermanentDelete}");
        sb.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"Timestamp (UTC): {DateTimeOffset.UtcNow:O}");

        try
        {
            Clipboard.SetText(sb.ToString());
            StatusMessage = "Copied anonymized diagnostic summary to clipboard.";
        }
        catch
        {
            StatusMessage = "Generated diagnostic summary.";
        }
    }

    [RelayCommand]
    private void OpenLogsFolder()
    {
        try
        {
            var logsDir = AppDataPaths.GetLogsDirectory();
            Directory.CreateDirectory(logsDir);
            StatusMessage = $"Opened logs directory: {logsDir}";
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{logsDir}\"",
                UseShellExecute = true
            });
        }
        catch
        {
            // Ignore shell launch error
        }
    }

    [RelayCommand]
    private void SimulateException()
    {
        _logger.LogInformation("User triggered simulated unhandled exception test from Settings.");
        StatusMessage = "Simulated exception thrown and logged to rolling log file.";
        throw new InvalidOperationException("Simulated unhandled exception to verify global exception logging.");
    }
}
