using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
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
        _ = _dashboardViewModel.RefreshDashboardAsync();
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
                _ = _dashboardViewModel.RefreshDashboardAsync();
                break;
            case AppPage.StorageAnalyzer:
                _ = _storageAnalyzerViewModel.RefreshAnalysisAsync();
                break;
            case AppPage.DuplicateFinder:
                _ = _duplicateFinderViewModel.InitializeAsync();
                break;
            case AppPage.LargeFiles:
                _ = _largeFilesViewModel.LoadLargeFilesAsync();
                break;
            case AppPage.JunkFiles:
                _ = _junkFilesViewModel.EvaluateJunkRulesAsync();
                break;
            case AppPage.CleanupAssistant:
                _ = _cleanupAssistantViewModel.LoadCleanupAssistantAsync();
                break;
            case AppPage.ScanHistory:
                _ = _scanHistoryViewModel.LoadHistoryAsync();
                break;
            case AppPage.Settings:
                _ = _settingsViewModel.LoadAsync();
                break;
        }
    }
}
