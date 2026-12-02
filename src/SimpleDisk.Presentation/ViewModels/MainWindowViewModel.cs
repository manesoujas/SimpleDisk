using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Application.Models;
using Wpf.Ui.Controls;

namespace SimpleDisk.Presentation.ViewModels;

/// <summary>
/// Shell ViewModel coordinating sidebar navigation and the active content page.
/// </summary>
public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly INavigationService _navigationService;
    private readonly ILogger<MainWindowViewModel> _logger;
    private readonly Dictionary<AppPage, PageViewModelBase> _pages;
    private readonly DashboardViewModel _dashboardViewModel;
    private readonly StorageAnalyzerViewModel _storageAnalyzerViewModel;
    private readonly DuplicateFinderViewModel _duplicateFinderViewModel;
    private readonly LargeFilesViewModel _largeFilesViewModel;
    private readonly JunkFilesViewModel _junkFilesViewModel;
    private readonly CleanupAssistantViewModel _cleanupAssistantViewModel;
    private readonly ScanHistoryViewModel _scanHistoryViewModel;
    private readonly SettingsViewModel _settingsViewModel;

    [ObservableProperty]
    private PageViewModelBase _currentPageViewModel;

    public MainWindowViewModel(
        INavigationService navigationService,
        ILogger<MainWindowViewModel> logger,
        DashboardViewModel dashboardViewModel,
        StorageAnalyzerViewModel storageAnalyzerViewModel,
        DuplicateFinderViewModel duplicateFinderViewModel,
        LargeFilesViewModel largeFilesViewModel,
        JunkFilesViewModel junkFilesViewModel,
        CleanupAssistantViewModel cleanupAssistantViewModel,
        ScanHistoryViewModel scanHistoryViewModel,
        SettingsViewModel settingsViewModel)
    {
        _navigationService = navigationService ?? throw new ArgumentNullException(nameof(navigationService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _dashboardViewModel = dashboardViewModel ?? throw new ArgumentNullException(nameof(dashboardViewModel));
        _storageAnalyzerViewModel = storageAnalyzerViewModel ?? throw new ArgumentNullException(nameof(storageAnalyzerViewModel));
        _duplicateFinderViewModel = duplicateFinderViewModel ?? throw new ArgumentNullException(nameof(duplicateFinderViewModel));
        _largeFilesViewModel = largeFilesViewModel ?? throw new ArgumentNullException(nameof(largeFilesViewModel));
        _junkFilesViewModel = junkFilesViewModel ?? throw new ArgumentNullException(nameof(junkFilesViewModel));
        _cleanupAssistantViewModel = cleanupAssistantViewModel ?? throw new ArgumentNullException(nameof(cleanupAssistantViewModel));
        _scanHistoryViewModel = scanHistoryViewModel ?? throw new ArgumentNullException(nameof(scanHistoryViewModel));
        _settingsViewModel = settingsViewModel ?? throw new ArgumentNullException(nameof(settingsViewModel));

        _pages = new Dictionary<AppPage, PageViewModelBase>
        {
            [AppPage.Dashboard] = dashboardViewModel,
            [AppPage.StorageAnalyzer] = storageAnalyzerViewModel,
            [AppPage.DuplicateFinder] = duplicateFinderViewModel,
            [AppPage.LargeFiles] = largeFilesViewModel,
            [AppPage.JunkFiles] = junkFilesViewModel,
            [AppPage.CleanupAssistant] = cleanupAssistantViewModel,
            [AppPage.ScanHistory] = scanHistoryViewModel,
            [AppPage.Settings] = settingsViewModel
        };

        PrimaryNavigationItems =
        [
            new NavigationItemViewModel
            {
                Page = AppPage.Dashboard,
                Title = "Dashboard",
                Icon = SymbolRegular.Home24,
                IsSelected = true
            },
            new NavigationItemViewModel
            {
                Page = AppPage.StorageAnalyzer,
                Title = "Storage Analyzer",
                Icon = SymbolRegular.HardDrive20
            },
            new NavigationItemViewModel
            {
                Page = AppPage.DuplicateFinder,
                Title = "Duplicate Finder",
                Icon = SymbolRegular.Copy24
            },
            new NavigationItemViewModel
            {
                Page = AppPage.LargeFiles,
                Title = "Large Files",
                Icon = SymbolRegular.DocumentSearch24
            },
            new NavigationItemViewModel
            {
                Page = AppPage.JunkFiles,
                Title = "Junk Files",
                Icon = SymbolRegular.Broom24
            },
            new NavigationItemViewModel
            {
                Page = AppPage.CleanupAssistant,
                Title = "Cleanup Assistant",
                Icon = SymbolRegular.ShieldCheckmark24
            },
            new NavigationItemViewModel
            {
                Page = AppPage.ScanHistory,
                Title = "Scan History",
                Icon = SymbolRegular.History24
            }
        ];

        SettingsNavigationItem = new NavigationItemViewModel
        {
            Page = AppPage.Settings,
            Title = "Settings",
            Icon = SymbolRegular.Settings24
        };

        _currentPageViewModel = dashboardViewModel;
        _navigationService.Navigated += OnNavigated;
        FireAndForget(_dashboardViewModel.RefreshDashboardAsync(), nameof(DashboardViewModel.RefreshDashboardAsync));
    }

    private void FireAndForget(Task task, string operationName)
    {
        _ = task.ContinueWith(
            t => _logger.LogError(t.Exception, "Unhandled exception in background page operation '{Operation}'.", operationName),
            System.Threading.CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);
    }

    public string ApplicationTitle { get; } = "SimpleDisk";

    public IReadOnlyList<NavigationItemViewModel> PrimaryNavigationItems { get; }

    public NavigationItemViewModel SettingsNavigationItem { get; }

    [RelayCommand]
    public void Navigate(AppPage page)
    {
        _navigationService.NavigateTo(page);
    }

    private void OnNavigated(object? sender, AppPage targetPage)
    {
        if (_pages.TryGetValue(targetPage, out var pageVm))
        {
            CurrentPageViewModel = pageVm;
        }

        foreach (var item in PrimaryNavigationItems)
        {
            item.IsSelected = item.Page == targetPage;
        }

        SettingsNavigationItem.IsSelected = targetPage == AppPage.Settings;

        switch (targetPage)
        {
            case AppPage.Dashboard:
                FireAndForget(_dashboardViewModel.RefreshDashboardAsync(), "Dashboard.Refresh");
                break;
            case AppPage.StorageAnalyzer:
                FireAndForget(_storageAnalyzerViewModel.RefreshAnalysisAsync(), "StorageAnalyzer.Refresh");
                break;
            case AppPage.DuplicateFinder:
                FireAndForget(_duplicateFinderViewModel.InitializeAsync(), "DuplicateFinder.Initialize");
                break;
            case AppPage.LargeFiles:
                FireAndForget(_largeFilesViewModel.LoadLargeFilesAsync(), "LargeFiles.Load");
                break;
            case AppPage.JunkFiles:
                FireAndForget(_junkFilesViewModel.EvaluateJunkRulesAsync(), "JunkFiles.Evaluate");
                break;
            case AppPage.CleanupAssistant:
                FireAndForget(_cleanupAssistantViewModel.LoadCleanupAssistantAsync(), "CleanupAssistant.Load");
                break;
            case AppPage.ScanHistory:
                FireAndForget(_scanHistoryViewModel.LoadHistoryAsync(), "ScanHistory.Load");
                break;
            case AppPage.Settings:
                FireAndForget(_settingsViewModel.LoadAsync(), "Settings.Load");
                break;
        }
    }
}
