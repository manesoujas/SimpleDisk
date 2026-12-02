using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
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
using SimpleDisk.Core.Categorization;
using SimpleDisk.Core.Formatting;
using SimpleDisk.Core.Indexing;
using SimpleDisk.Core.Models;
using SimpleDisk.Core.Policies;
using SimpleDisk.Presentation.Themes;

namespace SimpleDisk.Presentation.ViewModels;

public sealed record SearchSortOption(string Label, FileSearchSortOrder Order);

public sealed partial class FileSearchResultItemViewModel : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAddToBasket))]
    [NotifyPropertyChangedFor(nameof(BasketButtonLabel))]
    private bool _isInBasket;

    public FileSearchResultItemViewModel(FileSearchMatch match, bool isInBasket)
    {
        Match = match ?? throw new ArgumentNullException(nameof(match));
        _isInBasket = isInBasket;
        FormattedSize = ByteSizeFormatter.Format(match.SizeBytes);
        FormattedModified = match.LastModifiedUtc == DateTime.UnixEpoch
            ? "Unknown"
            : match.LastModifiedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        CategoryDisplayName = FileCategoryMap.GetDisplayName(match.Category);
    }

    public FileSearchMatch Match { get; }

    public string FullPath => Match.FullPath;

    public string FileName => Match.FileName;

    public string FolderPath => Match.FolderPath;

    public string FormattedSize { get; }

    public string FormattedModified { get; }

    public string CategoryDisplayName { get; }

    public bool IsProtected => Match.IsProtected;

    public bool CanAddToBasket => !IsProtected && !IsInBasket;

    public string BasketButtonLabel => IsProtected
        ? "Protected"
        : (IsInBasket ? "In Basket" : "+ Basket");
}

/// <summary>
/// ViewModel for the Storage Analyzer page with Interactive Squarified Treemap, Instant Global File Search,
/// LiveCharts2 category/folder charts, virtualized lazy-loaded folder explorer, breadcrumbs, age buckets, and extensions.
/// </summary>
public sealed partial class StorageAnalyzerViewModel : PageViewModelBase, IDisposable
{
    private readonly IScanService _scanService;
    private readonly IStorageAnalyzer _storageAnalyzer;
    private readonly IFileSearchService _fileSearchService;
    private readonly ICleanupBasket _cleanupBasket;
    private readonly IProtectedPathPolicy _protectedPathPolicy;
    private readonly INavigationService _navigationService;
    private CancellationTokenSource? _searchCts;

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

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanZoomOutTreemap))]
    private FolderNode? _currentTreemapFolder;

    [ObservableProperty]
    private ExtensionTable? _activeExtensionTable;

    [ObservableProperty]
    private TreemapTile? _selectedTreemapTile;

    [ObservableProperty]
    private string _treemapHeaderText = "Interactive Space Map";

    [ObservableProperty]
    private string _actionFeedbackMessage = string.Empty;

    [ObservableProperty]
    private string _searchQueryText = string.Empty;

    [ObservableProperty]
    private SearchSortOption _selectedSearchSortOption;

    [ObservableProperty]
    private bool _isSearching;

    [ObservableProperty]
    private bool _hasSearchQuery;

    [ObservableProperty]
    private bool _hasSearchResults;

    [ObservableProperty]
    private string _searchStatusText = "Type a filename, wildcard (*.iso), ext:mp4, >500MB, cat:video, or older:180d";

    public StorageAnalyzerViewModel(
        IScanService scanService,
        IStorageAnalyzer storageAnalyzer,
        IFileSearchService fileSearchService,
        ICleanupBasket cleanupBasket,
        IProtectedPathPolicy protectedPathPolicy,
        INavigationService navigationService)
        : base(
            pageKey: AppPage.StorageAnalyzer,
            title: "Storage Analyzer",
            description: "Interactive treemap, instant file search, category charts, file age buckets, and virtualized folder explorer.",
            emptyStateTitle: "Scan a Drive First",
            emptyStateMessage: "Run a read-only drive or folder scan on the Dashboard to unlock the interactive treemap, instant global search, category charts, and folder explorer.",
            emptyStateHint: "Analysis and search run off the UI thread over the in-memory index with zero disk I/O.")
    {
        _scanService = scanService ?? throw new ArgumentNullException(nameof(scanService));
        _storageAnalyzer = storageAnalyzer ?? throw new ArgumentNullException(nameof(storageAnalyzer));
        _fileSearchService = fileSearchService ?? throw new ArgumentNullException(nameof(fileSearchService));
        _cleanupBasket = cleanupBasket ?? throw new ArgumentNullException(nameof(cleanupBasket));
        _protectedPathPolicy = protectedPathPolicy ?? throw new ArgumentNullException(nameof(protectedPathPolicy));
        _navigationService = navigationService ?? throw new ArgumentNullException(nameof(navigationService));

        CategoryLegendItems = [];
        TopFolders = [];
        AgeBuckets = [];
        TopExtensions = [];
        RootFolderNodes = [];
        Breadcrumbs = [];
        SearchResults = [];
        SearchSortOptions =
        [
            new SearchSortOption("Largest first", FileSearchSortOrder.SizeDescending),
            new SearchSortOption("Newest modified", FileSearchSortOrder.ModifiedDescending),
            new SearchSortOption("Name (A–Z)", FileSearchSortOrder.NameAscending)
        ];
        _selectedSearchSortOption = SearchSortOptions[0];

        _scanService.ScanCompleted += (_, _) =>
        {
            var app = System.Windows.Application.Current;
            if (app?.Dispatcher is not null)
            {
                _ = app.Dispatcher.InvokeAsync(async () => await RefreshAnalysisAsync().ConfigureAwait(true));
            }
        };

        _cleanupBasket.BasketChanged += (_, _) =>
        {
            var app = System.Windows.Application.Current;
            if (app?.Dispatcher is not null)
            {
                _ = app.Dispatcher.InvokeAsync(SyncSearchBasketStates);
            }
        };
    }

    public ObservableCollection<CategoryUsageSummary> CategoryLegendItems { get; }

    public ObservableCollection<FolderSizeSummary> TopFolders { get; }

    public ObservableCollection<AgeBucketSummary> AgeBuckets { get; }

    public ObservableCollection<ExtensionUsageSummary> TopExtensions { get; }

    public ObservableCollection<FolderTreeItemViewModel> RootFolderNodes { get; }

    public ObservableCollection<BreadcrumbSegmentViewModel> Breadcrumbs { get; }

    public ObservableCollection<FileSearchResultItemViewModel> SearchResults { get; }

    public IReadOnlyList<SearchSortOption> SearchSortOptions { get; }

    public bool CanZoomOutTreemap => CurrentTreemapFolder?.Parent is not null;

    partial void OnSelectedFolderNodeChanged(FolderTreeItemViewModel? value)
    {
        RebuildBreadcrumbs(value);
        if (value?.BackingNode is not null && !ReferenceEquals(CurrentTreemapFolder, value.BackingNode))
        {
            CurrentTreemapFolder = value.BackingNode;
            UpdateTreemapHeader(value.BackingNode);
        }
    }

    partial void OnCurrentTreemapFolderChanged(FolderNode? value)
    {
        SelectedTreemapTile = null;
        UpdateTreemapHeader(value);
    }

    partial void OnSearchQueryTextChanged(string value)
    {
        HasSearchQuery = !string.IsNullOrWhiteSpace(value);
        _ = ScheduleSearchAsync(debounceMs: 150);
    }

    partial void OnSelectedSearchSortOptionChanged(SearchSortOption value)
    {
        if (HasSearchQuery)
        {
            _ = ScheduleSearchAsync(debounceMs: 0);
        }
    }

    [RelayCommand]
    public async Task RefreshAnalysisAsync()
    {
        var session = _scanService.LatestSession;
        if (session is null)
        {
            HasScanData = false;
            CurrentTreemapFolder = null;
            ActiveExtensionTable = null;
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

            ActiveExtensionTable = session.Extensions;
            PopulateFromAnalysis(session.RootNode, analysis);
            HasScanData = true;

            if (HasSearchQuery)
            {
                await ExecuteSearchNowAsync(CancellationToken.None).ConfigureAwait(true);
            }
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
    private void GoToCleanupAssistant()
    {
        _navigationService.NavigateTo(AppPage.CleanupAssistant);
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
    private void DrillDownTreemap(TreemapTile? tile)
    {
        if (tile is null || !tile.IsFolder || tile.IsAggregatedOther || CurrentTreemapFolder is null)
        {
            return;
        }

        var child = CurrentTreemapFolder.Subfolders.FirstOrDefault(
            f => string.Equals(f.FullPath, tile.FullPath, StringComparison.OrdinalIgnoreCase));

        if (child is null)
        {
            return;
        }

        CurrentTreemapFolder = child;
        SyncTreeSelectionToFolder(child);
    }

    [RelayCommand]
    private void ZoomOutTreemap()
    {
        var parent = CurrentTreemapFolder?.Parent;
        if (parent is null)
        {
            return;
        }

        CurrentTreemapFolder = parent;
        if (SelectedFolderNode?.Parent is not null)
        {
            SelectedFolderNode.Parent.IsSelected = true;
            SelectedFolderNode = SelectedFolderNode.Parent;
        }
        else if (RootFolderNodes.Count > 0)
        {
            SyncTreeSelectionToFolder(parent);
        }
    }

    [RelayCommand]
    private void ResetTreemapToRoot()
    {
        var root = _scanService.LatestSession?.RootNode;
        if (root is null)
        {
            return;
        }

        CurrentTreemapFolder = root;
        if (RootFolderNodes.Count > 0)
        {
            RootFolderNodes[0].IsExpanded = true;
            RootFolderNodes[0].IsSelected = true;
            SelectedFolderNode = RootFolderNodes[0];
        }
    }

    [RelayCommand]
    private void OpenTileInExplorer(TreemapTile? tile)
    {
        var target = tile ?? SelectedTreemapTile;
        if (target is null || target.IsAggregatedOther || string.IsNullOrWhiteSpace(target.FullPath))
        {
            return;
        }

        OpenPathInExplorer(target.FullPath, target.IsFolder);
    }

    [RelayCommand]
    private void CopyTilePath(TreemapTile? tile)
    {
        var target = tile ?? SelectedTreemapTile;
        if (target is null || target.IsAggregatedOther || string.IsNullOrWhiteSpace(target.FullPath))
        {
            return;
        }

        Clipboard.SetText(target.FullPath);
        ActionFeedbackMessage = $"Copied path: {target.FullPath}";
    }

    [RelayCommand]
    private void AddTileToCleanupBasket(TreemapTile? tile)
    {
        var target = tile ?? SelectedTreemapTile;
        if (target is null || target.IsFolder || target.IsAggregatedOther)
        {
            return;
        }

        if (_protectedPathPolicy.IsProtected(target.FullPath))
        {
            ActionFeedbackMessage = $"Blocked: '{target.DisplayName}' is in a protected system/profile path and cannot be added to cleanup.";
            return;
        }

        var folderPath = Path.GetDirectoryName(target.FullPath) ?? string.Empty;
        var modifiedUtc = File.Exists(target.FullPath)
            ? File.GetLastWriteTimeUtc(target.FullPath)
            : DateTime.UtcNow;

        _cleanupBasket.AddOrUpdate(new CleanupBasketItem(
            FullPath: target.FullPath,
            FileName: target.DisplayName,
            FolderPath: folderPath,
            SizeBytes: target.SizeBytes,
            LastModifiedUtc: modifiedUtc,
            SourceTag: "Storage Analyzer Treemap"));

        ActionFeedbackMessage = $"Added '{target.DisplayName}' ({ByteSizeFormatter.Format(target.SizeBytes)}) to Cleanup Basket for dry-run review.";
    }

    [RelayCommand]
    private void ClearSearch()
    {
        SearchQueryText = string.Empty;
        SearchResults.Clear();
        HasSearchResults = false;
        SearchStatusText = "Type a filename, wildcard (*.iso), ext:mp4, >500MB, cat:video, or older:180d";
    }

    [RelayCommand]
    private static void OpenSearchResultInExplorer(FileSearchResultItemViewModel? item)
    {
        if (item is null || string.IsNullOrWhiteSpace(item.FullPath))
        {
            return;
        }

        OpenPathInExplorer(item.FullPath, isFolder: false);
    }

    [RelayCommand]
    private void CopySearchResultPath(FileSearchResultItemViewModel? item)
    {
        if (item is null || string.IsNullOrWhiteSpace(item.FullPath))
        {
            return;
        }

        Clipboard.SetText(item.FullPath);
        ActionFeedbackMessage = $"Copied path: {item.FullPath}";
    }

    [RelayCommand]
    private void AddSearchResultToBasket(FileSearchResultItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        if (item.IsProtected || _protectedPathPolicy.IsProtected(item.FullPath))
        {
            ActionFeedbackMessage = $"Blocked: '{item.FileName}' is in a protected path and cannot be added to cleanup.";
            return;
        }

        _cleanupBasket.AddOrUpdate(new CleanupBasketItem(
            FullPath: item.FullPath,
            FileName: item.FileName,
            FolderPath: item.FolderPath,
            SizeBytes: item.Match.SizeBytes,
            LastModifiedUtc: item.Match.LastModifiedUtc,
            SourceTag: "Instant File Search"));

        item.IsInBasket = true;
        ActionFeedbackMessage = $"Added '{item.FileName}' ({item.FormattedSize}) to Cleanup Basket for dry-run review.";
    }

    [RelayCommand]
    private void OpenSelectedFolderInExplorer(FolderTreeItemViewModel? target)
    {
        var folder = target ?? SelectedFolderNode;
        if (folder is null || string.IsNullOrWhiteSpace(folder.FullPath))
        {
            return;
        }

        OpenPathInExplorer(folder.FullPath, isFolder: true);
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
        ActionFeedbackMessage = $"Copied path: {folder.FullPath}";
    }

    private async Task ScheduleSearchAsync(int debounceMs)
    {
        _searchCts?.Cancel();
        _searchCts?.Dispose();
        _searchCts = new CancellationTokenSource();
        var token = _searchCts.Token;

        if (string.IsNullOrWhiteSpace(SearchQueryText))
        {
            SearchResults.Clear();
            HasSearchResults = false;
            IsSearching = false;
            SearchStatusText = "Type a filename, wildcard (*.iso), ext:mp4, >500MB, cat:video, or older:180d";
            return;
        }

        try
        {
            if (debounceMs > 0)
            {
                await Task.Delay(debounceMs, token).ConfigureAwait(true);
            }

            await ExecuteSearchNowAsync(token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // Superseded by newer keystroke
        }
    }

    private async Task ExecuteSearchNowAsync(CancellationToken cancellationToken)
    {
        var session = _scanService.LatestSession;
        if (session is null)
        {
            SearchResults.Clear();
            HasSearchResults = false;
            SearchStatusText = "Scan a drive first to search indexed files.";
            return;
        }

        IsSearching = true;
        try
        {
            var result = await _fileSearchService.SearchAsync(
                session,
                SearchQueryText,
                SelectedSearchSortOption.Order,
                maxResults: 250,
                cancellationToken: cancellationToken).ConfigureAwait(true);

            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            SearchResults.Clear();
            foreach (var match in result.Matches)
            {
                SearchResults.Add(new FileSearchResultItemViewModel(match, _cleanupBasket.Contains(match.FullPath)));
            }

            HasSearchResults = SearchResults.Count > 0;
            SearchStatusText = result.TotalMatchedCount == 0
                ? $"No files matched '{result.Query}' ({result.Duration.TotalMilliseconds:F0} ms)."
                : result.IsTruncated
                    ? $"Showing top {result.Matches.Count:N0} of {result.TotalMatchedCount:N0} matches ({ByteSizeFormatter.Format(result.TotalMatchedBytes)}) in {result.Duration.TotalMilliseconds:F0} ms"
                    : $"{result.TotalMatchedCount:N0} match(es) ({ByteSizeFormatter.Format(result.TotalMatchedBytes)}) found in {result.Duration.TotalMilliseconds:F0} ms";
        }
        finally
        {
            IsSearching = false;
        }
    }

    private void SyncSearchBasketStates()
    {
        foreach (var item in SearchResults)
        {
            item.IsInBasket = _cleanupBasket.Contains(item.FullPath);
        }
    }

    private void SyncTreeSelectionToFolder(FolderNode target)
    {
        if (RootFolderNodes.Count == 0)
        {
            return;
        }

        var pathChain = new Stack<FolderNode>();
        var cursor = target;
        while (cursor is not null)
        {
            pathChain.Push(cursor);
            cursor = cursor.Parent;
        }

        var currentVm = RootFolderNodes[0];
        if (pathChain.Count > 0 && ReferenceEquals(pathChain.Peek(), currentVm.BackingNode))
        {
            pathChain.Pop();
        }

        while (pathChain.Count > 0)
        {
            var nextNode = pathChain.Pop();
            currentVm.IsExpanded = true;
            currentVm.EnsureChildrenLoaded();
            var match = currentVm.Children.FirstOrDefault(c => ReferenceEquals(c.BackingNode, nextNode));
            if (match is null)
            {
                break;
            }

            currentVm = match;
        }

        currentVm.IsSelected = true;
        SelectedFolderNode = currentVm;
    }

    private void UpdateTreemapHeader(FolderNode? folder)
    {
        if (folder is null)
        {
            TreemapHeaderText = "Interactive Space Map";
            return;
        }

        TreemapHeaderText =
            $"Interactive Space Map — {folder.FullPath} ({ByteSizeFormatter.Format(folder.TotalBytes)} • {folder.TotalFileCount:N0} files)";
    }

    private static void OpenPathInExplorer(string fullPath, bool isFolder)
    {
        if (isFolder && Directory.Exists(fullPath))
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{fullPath}\"")
            {
                UseShellExecute = true
            });
            return;
        }

        if (File.Exists(fullPath))
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{fullPath}\"")
            {
                UseShellExecute = true
            });
            return;
        }

        var dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"")
            {
                UseShellExecute = true
            });
        }
    }

    private void PopulateFromAnalysis(FolderNode rootNode, StorageAnalysisResult analysis)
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
        CurrentTreemapFolder = rootNode;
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

    public void Dispose()
    {
        _searchCts?.Cancel();
        _searchCts?.Dispose();
        _searchCts = null;
    }
}
