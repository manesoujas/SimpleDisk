using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Application.Models;
using SimpleDisk.Core.Analysis;
using SimpleDisk.Core.Formatting;
using SimpleDisk.Presentation.Themes;

namespace SimpleDisk.Presentation.ViewModels;

/// <summary>
/// ViewModel for the Storage Analyzer page with LiveCharts2 category/folder charts,
/// virtualized lazy-loaded folder explorer, breadcrumb bar, age buckets, and extension breakdown.
/// </summary>
public sealed partial class StorageAnalyzerViewModel : PageViewModelBase
{
    private readonly IScanService _scanService;
    private readonly IStorageAnalyzer _storageAnalyzer;
    private readonly INavigationService _navigationService;

    [ObservableProperty]
    private bool _hasScanData;

    [ObservableProperty]
    private bool _isAnalyzing;

    [ObservableProperty]
    private string _scanSummaryHeader = "No scan active";

    [ObservableProperty]
    private string _lastAccessedNote = StorageAnalysisResult.DefaultLastAccessedNote;

    [ObservableProperty]
    private ISeries[] _categoryPieSeries = [];

    [ObservableProperty]
    private ISeries[] _topFoldersBarSeries = [];

    [ObservableProperty]
    private Axis[] _topFoldersXAxes = [];

    [ObservableProperty]
    private Axis[] _topFoldersYAxes = [];

    [ObservableProperty]
    private FolderTreeItemViewModel? _selectedFolderNode;

    public StorageAnalyzerViewModel(
        IScanService scanService,
        IStorageAnalyzer storageAnalyzer,
        INavigationService navigationService)
        : base(
            pageKey: AppPage.StorageAnalyzer,
            title: "Storage Analyzer",
            description: "Visual breakdown of disk usage by category, top folders, file age buckets, and folder hierarchy.",
            emptyStateTitle: "Scan a Drive First",
            emptyStateMessage: "Run a read-only drive or folder scan on the Dashboard to unlock category charts, top folder rankings, and the interactive folder explorer.",
            emptyStateHint: "Analysis runs off the UI thread and stays responsive even with 1M+ files.")
    {
        _scanService = scanService ?? throw new ArgumentNullException(nameof(scanService));
        _storageAnalyzer = storageAnalyzer ?? throw new ArgumentNullException(nameof(storageAnalyzer));
        _navigationService = navigationService ?? throw new ArgumentNullException(nameof(navigationService));

        CategoryLegendItems = [];
        TopFolders = [];
        AgeBuckets = [];
        TopExtensions = [];
        RootFolderNodes = [];
        Breadcrumbs = [];

        _scanService.ScanCompleted += (_, _) =>
        {
            var app = System.Windows.Application.Current;
            if (app?.Dispatcher is not null)
            {
                _ = app.Dispatcher.InvokeAsync(async () => await RefreshAnalysisAsync().ConfigureAwait(true));
            }
        };
    }

    public ObservableCollection<CategoryUsageSummary> CategoryLegendItems { get; }

    public ObservableCollection<FolderSizeSummary> TopFolders { get; }

    public ObservableCollection<AgeBucketSummary> AgeBuckets { get; }

    public ObservableCollection<ExtensionUsageSummary> TopExtensions { get; }

    public ObservableCollection<FolderTreeItemViewModel> RootFolderNodes { get; }

    public ObservableCollection<BreadcrumbSegmentViewModel> Breadcrumbs { get; }

    partial void OnSelectedFolderNodeChanged(FolderTreeItemViewModel? value)
    {
        RebuildBreadcrumbs(value);
    }

    [RelayCommand]
    public async Task RefreshAnalysisAsync()
    {
        var session = _scanService.LatestSession;
        if (session is null)
        {
            HasScanData = false;
            return;
        }

        IsAnalyzing = true;
        try
        {
            var analysis = _storageAnalyzer.LatestAnalysis;
            if (analysis is null || analysis.ScanSessionId != session.Id)
            {
                analysis = await _storageAnalyzer.AnalyzeAsync(session).ConfigureAwait(true);
            }

            PopulateFromAnalysis(session.RootNode, analysis);
            HasScanData = true;
        }
        finally
        {
            IsAnalyzing = false;
        }
    }

    [RelayCommand]
    private void GoToDashboard()
    {
        _navigationService.NavigateTo(AppPage.Dashboard);
    }

    [RelayCommand]
    private void NavigateBreadcrumb(BreadcrumbSegmentViewModel? segment)
    {
        if (segment?.TargetNode is null)
        {
            return;
        }

        segment.TargetNode.IsExpanded = true;
        segment.TargetNode.IsSelected = true;
        SelectedFolderNode = segment.TargetNode;
    }

    [RelayCommand]
    private void OpenSelectedFolderInExplorer(FolderTreeItemViewModel? target)
    {
        var folder = target ?? SelectedFolderNode;
        if (folder is null || string.IsNullOrWhiteSpace(folder.FullPath) || !Directory.Exists(folder.FullPath))
        {
            return;
        }

        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder.FullPath}\"")
        {
            UseShellExecute = true
        });
    }

    [RelayCommand]
    private void CopySelectedFolderPath(FolderTreeItemViewModel? target)
    {
        var folder = target ?? SelectedFolderNode;
        if (folder is null || string.IsNullOrWhiteSpace(folder.FullPath))
        {
            return;
        }

        Clipboard.SetText(folder.FullPath);
    }

    private void PopulateFromAnalysis(SimpleDisk.Core.Indexing.FolderNode rootNode, StorageAnalysisResult analysis)
    {
        ScanSummaryHeader =
            $"{analysis.Drive.DisplayName} • {ByteSizeFormatter.Format(analysis.TotalScannedBytes)} across {analysis.TotalScannedFiles:N0} files & {analysis.TotalScannedFolders:N0} folders (Analyzed in {analysis.AnalysisDuration.TotalMilliseconds:F0} ms)";
        LastAccessedNote = analysis.LastAccessedReliabilityNote;

        CategoryLegendItems.Clear();
        var pieSeries = new List<ISeries>();
        foreach (var cat in analysis.CategoryUsages)
        {
            CategoryLegendItems.Add(cat);
            if (cat.TotalBytes <= 0)
            {
                continue;
            }

            var color = ChartPalette.GetCategoryColor(cat.Category);
            var sizeMb = Math.Round(cat.TotalBytes / (1024.0 * 1024.0), 2);
            pieSeries.Add(new PieSeries<double>
            {
                Name = $"{cat.DisplayName} ({ByteSizeFormatter.Format(cat.TotalBytes)})",
                Values = [sizeMb],
                InnerRadius = 56,
                Fill = new SolidColorPaint(color),
                Stroke = new SolidColorPaint(ChartPalette.BackgroundCard) { StrokeThickness = 2 }
            });
        }

        CategoryPieSeries = [.. pieSeries];

        TopFolders.Clear();
        var folderLabels = new List<string>();
        var folderValuesMb = new List<double>();

        foreach (var folder in analysis.TopFolders.Take(8))
        {
            TopFolders.Add(folder);
            folderLabels.Add(folder.FolderName);
            folderValuesMb.Add(Math.Round(folder.TotalBytes / (1024.0 * 1024.0), 2));
        }

        TopFoldersBarSeries =
        [
            new ColumnSeries<double>
            {
                Name = "Size (MB)",
                Values = folderValuesMb,
                Fill = new SolidColorPaint(ChartPalette.AccentPrimary),
                Stroke = null,
                MaxBarWidth = 36,
                Rx = 6,
                Ry = 6
            }
        ];

        TopFoldersXAxes =
        [
            new Axis
            {
                Labels = folderLabels,
                LabelsPaint = new SolidColorPaint(ChartPalette.TextSecondary),
                SeparatorsPaint = null,
                TextSize = 12
            }
        ];

        TopFoldersYAxes =
        [
            new Axis
            {
                LabelsPaint = new SolidColorPaint(ChartPalette.TextSecondary),
                SeparatorsPaint = new SolidColorPaint(ChartPalette.BorderSubtle) { StrokeThickness = 1 },
                TextSize = 12,
                MinLimit = 0
            }
        ];

        AgeBuckets.Clear();
        foreach (var bucket in analysis.AgeBuckets)
        {
            AgeBuckets.Add(bucket);
        }

        TopExtensions.Clear();
        foreach (var ext in analysis.TopExtensions.Take(12))
        {
            TopExtensions.Add(ext);
        }

        RootFolderNodes.Clear();
        var rootVm = new FolderTreeItemViewModel(rootNode)
        {
            IsExpanded = true,
            IsSelected = true
        };
        RootFolderNodes.Add(rootVm);
        SelectedFolderNode = rootVm;
    }

    private void RebuildBreadcrumbs(FolderTreeItemViewModel? current)
    {
        Breadcrumbs.Clear();
        if (current is null)
        {
            return;
        }

        var chain = new Stack<BreadcrumbSegmentViewModel>();
        var cursor = current;
        while (cursor is not null && !cursor.IsPlaceholder)
        {
            chain.Push(new BreadcrumbSegmentViewModel(cursor.Name, cursor));
            cursor = cursor.Parent;
        }

        while (chain.Count > 0)
        {
            Breadcrumbs.Add(chain.Pop());
        }
    }
}

