using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Application.Models;
using SimpleDisk.Core.Entities;

namespace SimpleDisk.Presentation.ViewModels;

/// <summary>
/// ViewModel for the Settings page, backed by SQLite persistence via <see cref="ISettingsService"/>.
/// </summary>
public sealed partial class SettingsViewModel : PageViewModelBase
{
    private readonly ISettingsService _settingsService;
    private readonly ILogger<SettingsViewModel> _logger;

    [ObservableProperty]
    private string _theme = AppSettings.LockedThemeName;

    [ObservableProperty]
    private bool _includeNetworkDrives;

    [ObservableProperty]
    private int _largeFileThresholdMb = AppSettings.DefaultLargeFileThresholdMb;

    [ObservableProperty]
    private string _statusMessage = "Settings are stored locally in %LocalAppData%\\SimpleDisk\\simpledisk.db.";

    public SettingsViewModel(
        ISettingsService settingsService,
        ILogger<SettingsViewModel> logger)
        : base(
            pageKey: AppPage.Settings,
            title: "Settings",
            description: "Configure scan preferences, large file thresholds, and local diagnostics.",
            emptyStateTitle: "Local Privacy & Safety",
            emptyStateMessage: "SimpleDisk operates 100% locally. No telemetry, network calls, or file contents ever leave your computer.",
            emptyStateHint: "Protected system paths are strictly enforced at all times.")
    {
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public IReadOnlyList<int> ThresholdPresetsMb { get; } = [100, 250, 500, 1024, 2048];

    [RelayCommand]
    public async Task LoadAsync()
    {
        var current = await _settingsService.GetSettingsAsync().ConfigureAwait(true);
        Theme = current.Theme;
        IncludeNetworkDrives = current.IncludeNetworkDrives;
        LargeFileThresholdMb = current.LargeFileThresholdMb;
    }

    [RelayCommand]
    public async Task SaveAsync()
    {
        var current = await _settingsService.GetSettingsAsync().ConfigureAwait(true);
        current.Theme = AppSettings.LockedThemeName;
        current.IncludeNetworkDrives = IncludeNetworkDrives;
        current.LargeFileThresholdMb = LargeFileThresholdMb;

        await _settingsService.SaveSettingsAsync(current).ConfigureAwait(true);

        Theme = current.Theme;
        LargeFileThresholdMb = current.LargeFileThresholdMb;
        StatusMessage = $"Settings saved at {DateTime.Now:HH:mm:ss}.";
    }

    [RelayCommand]
    public async Task ResetDefaultsAsync()
    {
        IncludeNetworkDrives = false;
        LargeFileThresholdMb = AppSettings.DefaultLargeFileThresholdMb;
        Theme = AppSettings.LockedThemeName;
        await SaveAsync().ConfigureAwait(true);
        StatusMessage = "Settings reset to defaults and saved.";
    }

    [RelayCommand]
    private void SimulateException()
    {
        _logger.LogInformation("User triggered simulated unhandled exception test from Settings.");
        StatusMessage = "Simulated exception thrown and logged to rolling log file.";
        throw new InvalidOperationException("Simulated unhandled exception to verify global exception logging.");
    }
}

