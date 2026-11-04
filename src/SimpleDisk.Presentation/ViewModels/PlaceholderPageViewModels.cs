using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using Microsoft.Win32;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Application.Models;
using SimpleDisk.Core.Entities;
using SimpleDisk.Core.Formatting;
using SimpleDisk.Presentation.Themes;

namespace SimpleDisk.Presentation.ViewModels;

public sealed record SnapshotOptionItem(string DisplayText, ScanSnapshotRecord Snapshot);

public sealed record ComparisonDeltaRowViewModel(
    string Name,
    string EarlierSizeText,
    string LaterSizeText,
    string DeltaText,
    bool IsGrowth);

public sealed record CleanupHistoryRowViewModel(
    string HeaderText,
    string ModeText,
    string StatsText,
    string ExecutedLocalText);

/// <summary>
/// ViewModel for the Phase 7 Scan History, Snapshot Comparison, Used-Space Trend Chart, and Offline Report Export page.
/// </summary>
public sealed partial class ScanHistoryViewModel : PageViewModelBase
{
    private readonly IScanHistoryStore _scanHistoryStore;
    private readonly IScanSnapshotStore _snapshotStore;
    private readonly IQuarantineStore _quarantineStore;
    private readonly IStorageInsightEngine _insightEngine;
    private readonly IReportExporter _reportExporter;
    private readonly IScanService _scanService;
    private readonly IStorageAnalyzer _storageAnalyzer;
    private readonly IDuplicateDetector _duplicateDetector;
    private readonly IRecommendationEngine _recommendationEngine;
    private readonly ISettingsService _settingsService;

    [ObservableProperty]
    private bool _hasHistory;

    [ObservableProperty]
    private bool _hasComparison;

    [ObservableProperty]
    private bool _hasCleanupHistory;

    [ObservableProperty]
    private SnapshotOptionItem? _selectedEarlierSnapshot;

    [ObservableProperty]
    private SnapshotOptionItem? _selectedLaterSnapshot;

    [ObservableProperty]
    private string _comparisonSummaryText = "Select two snapshots of a volume and click 'Compare Snapshots' to inspect folder and category growth.";

    [ObservableProperty]
    private string _exportStatusMessage = string.Empty;

    [ObservableProperty]
    private ISeries[] _trendSeries = [];

    [ObservableProperty]
    private Axis[] _trendXAxes = [];

    [ObservableProperty]
    private Axis[] _trendYAxes = [];

    public ScanHistoryViewModel(
        IScanHistoryStore scanHistoryStore,
        IScanSnapshotStore snapshotStore,
        IQuarantineStore quarantineStore,
        IStorageInsightEngine insightEngine,
        IReportExporter reportExporter,
        IScanService scanService,
        IStorageAnalyzer storageAnalyzer,
        IDuplicateDetector duplicateDetector,
        IRecommendationEngine recommendationEngine,
        ISettingsService settingsService)
        : base(
            pageKey: AppPage.ScanHistory,
            title: "Scan History & Trends",
            description: "Review persisted scan summaries, compare any two snapshots to see what grew or shrank, and export offline HTML/CSV reports.",
            emptyStateTitle: "No Scan History Recorded Yet",
            emptyStateMessage: "Every completed, cancelled, or disconnected scan records a compact summary row and snapshot in SQLite without storing individual file paths.",
            emptyStateHint: "Run two scans to compare folder growth over time or export an anonymized offline HTML report.")
    {
        _scanHistoryStore = scanHistoryStore ?? throw new ArgumentNullException(nameof(scanHistoryStore));
        _snapshotStore = snapshotStore ?? throw new ArgumentNullException(nameof(snapshotStore));
        _quarantineStore = quarantineStore ?? throw new ArgumentNullException(nameof(quarantineStore));
        _insightEngine = insightEngine ?? throw new ArgumentNullException(nameof(insightEngine));
        _reportExporter = reportExporter ?? throw new ArgumentNullException(nameof(reportExporter));
        _scanService = scanService ?? throw new ArgumentNullException(nameof(scanService));
        _storageAnalyzer = storageAnalyzer ?? throw new ArgumentNullException(nameof(storageAnalyzer));
        _duplicateDetector = duplicateDetector ?? throw new ArgumentNullException(nameof(duplicateDetector));
        _recommendationEngine = recommendationEngine ?? throw new ArgumentNullException(nameof(recommendationEngine));
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));

        RecentScans = [];
        SnapshotOptions = [];
        FolderComparisonRows = [];
        CategoryComparisonRows = [];
        RecentCleanupOperations = [];
    }

    public ObservableCollection<ScanHistoryItemViewModel> RecentScans { get; }

    public ObservableCollection<SnapshotOptionItem> SnapshotOptions { get; }

    public ObservableCollection<ComparisonDeltaRowViewModel> FolderComparisonRows { get; }

    public ObservableCollection<ComparisonDeltaRowViewModel> CategoryComparisonRows { get; }

    public ObservableCollection<CleanupHistoryRowViewModel> RecentCleanupOperations { get; }

    [RelayCommand]
    public async Task LoadHistoryAsync()
    {
        var records = await _scanHistoryStore.GetRecentScansAsync(50).ConfigureAwait(true);
        RecentScans.Clear();
        foreach (var record in records)
        {
            RecentScans.Add(new ScanHistoryItemViewModel(record));
        }

        HasHistory = RecentScans.Count > 0;
        BuildTrendChart(records);

        var snapshots = await _snapshotStore.GetVolumeSnapshotsAsync(string.Empty).ConfigureAwait(true);
        SnapshotOptions.Clear();
        foreach (var snap in snapshots)
        {
            var label = $"{snap.VolumeId} • {snap.CapturedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss} ({ByteSizeFormatter.Format(snap.TotalScannedBytes)})";
            SnapshotOptions.Add(new SnapshotOptionItem(label, snap));
        }

        if (SnapshotOptions.Count >= 2)
        {
            SelectedLaterSnapshot = SnapshotOptions[0];
            SelectedEarlierSnapshot = SnapshotOptions[1];
            CompareSelectedSnapshots();
        }
        else if (SnapshotOptions.Count == 1)
        {
            SelectedLaterSnapshot = SnapshotOptions[0];
            SelectedEarlierSnapshot = SnapshotOptions[0];
        }

        var cleanupOps = await _quarantineStore.GetRecentOperationsAsync(25).ConfigureAwait(true);
        RecentCleanupOperations.Clear();
        foreach (var op in cleanupOps)
        {
            RecentCleanupOperations.Add(new CleanupHistoryRowViewModel(
                HeaderText: $"{op.DriveLabel} ({op.RootPath})",
                ModeText: op.IsDryRun ? "DRY-RUN PREVIEW" : op.PrimaryMode.ToString().ToUpperInvariant(),
                StatsText: $"Reclaimed: {ByteSizeFormatter.Format(op.BytesReclaimed)} • Succeeded: {op.SucceededCount:N0} • Skipped: {op.SkippedCount:N0} • Failed: {op.FailedCount:N0}",
                ExecutedLocalText: op.ExecutedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)));
        }

        HasCleanupHistory = RecentCleanupOperations.Count > 0;
    }

    [RelayCommand]
    private void CompareSelectedSnapshots()
    {
        if (SelectedEarlierSnapshot is null || SelectedLaterSnapshot is null)
        {
            ComparisonSummaryText = "Select both an earlier snapshot and a later snapshot to compare.";
            HasComparison = false;
            return;
        }

        var report = _insightEngine.CompareSnapshots(
            SelectedEarlierSnapshot.Snapshot,
            SelectedLaterSnapshot.Snapshot);

        var sign = report.TotalBytesDelta >= 0 ? "+" : "-";
        ComparisonSummaryText =
            $"Volume {SelectedLaterSnapshot.Snapshot.VolumeId}: Total change {sign}{ByteSizeFormatter.Format(Math.Abs(report.TotalBytesDelta))} " +
            $"between {report.EarlierDateUtc.ToLocalTime():yyyy-MM-dd HH:mm} and {report.LaterDateUtc.ToLocalTime():yyyy-MM-dd HH:mm}.";

        FolderComparisonRows.Clear();
        foreach (var item in report.FolderDeltas.Take(10))
        {
            var itemSign = item.DeltaBytes >= 0 ? "+" : "-";
            FolderComparisonRows.Add(new ComparisonDeltaRowViewModel(
                Name: item.Name,
                EarlierSizeText: ByteSizeFormatter.Format(item.EarlierBytes),
                LaterSizeText: ByteSizeFormatter.Format(item.LaterBytes),
                DeltaText: $"{itemSign}{ByteSizeFormatter.Format(Math.Abs(item.DeltaBytes))}",
                IsGrowth: item.DeltaBytes > 0));
        }

        CategoryComparisonRows.Clear();
        foreach (var item in report.CategoryDeltas.Take(10))
        {
            var itemSign = item.DeltaBytes >= 0 ? "+" : "-";
            CategoryComparisonRows.Add(new ComparisonDeltaRowViewModel(
                Name: item.Name,
                EarlierSizeText: ByteSizeFormatter.Format(item.EarlierBytes),
                LaterSizeText: ByteSizeFormatter.Format(item.LaterBytes),
                DeltaText: $"{itemSign}{ByteSizeFormatter.Format(Math.Abs(item.DeltaBytes))}",
                IsGrowth: item.DeltaBytes > 0));
        }

        HasComparison = FolderComparisonRows.Count > 0 || CategoryComparisonRows.Count > 0;
    }

    [RelayCommand]
    public async Task ExportHtmlReportAsync()
    {
        var session = _scanService.LatestSession;
        var analysis = _storageAnalyzer.LatestAnalysis;
        if (session is null || analysis is null)
        {
            ExportStatusMessage = "Please scan a drive on the Dashboard first before exporting a report.";
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Export Offline HTML Storage Report",
            Filter = "HTML Report (*.html)|*.html",
            FileName = $"SimpleDisk_Report_{DateTime.Now:yyyyMMdd_HHmmss}.html"
        };

        if (dialog.ShowDialog() != true || string.IsNullOrWhiteSpace(dialog.FileName))
        {
            return;
        }

        var settings = await _settingsService.GetSettingsAsync().ConfigureAwait(true);
        var recommendations = await _recommendationEngine.EvaluateAsync(session, _duplicateDetector.LatestResult).ConfigureAwait(true);
        var cleanupHistory = await _quarantineStore.GetRecentOperationsAsync(25).ConfigureAwait(true);

        var html = _reportExporter.GenerateHtmlReport(
            session,
            analysis,
            _duplicateDetector.LatestResult,
            recommendations,
            cleanupHistory,
            settings.AnonymizeExportedPaths);

        await File.WriteAllTextAsync(dialog.FileName, html, Encoding.UTF8).ConfigureAwait(true);
        ExportStatusMessage = $"Offline HTML report saved to '{dialog.FileName}' (Anonymized paths: {settings.AnonymizeExportedPaths}).";
    }

    [RelayCommand]
    public async Task ExportCsvReportAsync()
    {
        var session = _scanService.LatestSession;
        var analysis = _storageAnalyzer.LatestAnalysis;
        if (session is null || analysis is null)
        {
            ExportStatusMessage = "Please scan a drive on the Dashboard first before exporting a CSV summary.";
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Export CSV Storage Summary",
            Filter = "CSV File (*.csv)|*.csv",
            FileName = $"SimpleDisk_Summary_{DateTime.Now:yyyyMMdd_HHmmss}.csv"
        };

        if (dialog.ShowDialog() != true || string.IsNullOrWhiteSpace(dialog.FileName))
        {
            return;
        }

        var settings = await _settingsService.GetSettingsAsync().ConfigureAwait(true);
        var recommendations = await _recommendationEngine.EvaluateAsync(session, _duplicateDetector.LatestResult).ConfigureAwait(true);

        var csv = _reportExporter.GenerateCsvReport(
            analysis,
            _duplicateDetector.LatestResult,
            recommendations,
            settings.AnonymizeExportedPaths);

        await File.WriteAllTextAsync(dialog.FileName, csv, Encoding.UTF8).ConfigureAwait(true);
        ExportStatusMessage = $"CSV summary saved to '{dialog.FileName}' (Anonymized paths: {settings.AnonymizeExportedPaths}).";
    }

    private void BuildTrendChart(IReadOnlyList<ScanRecord> records)
    {
        var chronological = records
            .OrderBy(r => r.StartedAtUtc)
            .TakeLast(15)
            .ToArray();

        if (chronological.Length == 0)
        {
            TrendSeries = [];
            TrendXAxes = [];
            TrendYAxes = [];
            return;
        }

        var valuesGb = chronological
            .Select(r => Math.Round(r.TotalBytes / (1024.0 * 1024.0 * 1024.0), 2))
            .ToArray();

        var labels = chronological
            .Select(r => $"{r.DriveLabel} {r.StartedAtUtc.ToLocalTime():MM/dd HH:mm}")
            .ToArray();

        TrendSeries =
        [
            new LineSeries<double>
            {
                Name = "Scanned Space (GB)",
                Values = valuesGb,
                Stroke = new SolidColorPaint(ChartPalette.AccentPrimary) { StrokeThickness = 3 },
                Fill = null,
                GeometrySize = 8,
                GeometryStroke = new SolidColorPaint(ChartPalette.AccentPrimary) { StrokeThickness = 2 }
            }
        ];

        TrendXAxes =
        [
            new Axis
            {
                Labels = labels,
                LabelsPaint = new SolidColorPaint(ChartPalette.TextSecondary),
                TextSize = 11
            }
        ];

        TrendYAxes =
        [
            new Axis
            {
                Name = "GB",
                NamePaint = new SolidColorPaint(ChartPalette.TextSecondary),
                LabelsPaint = new SolidColorPaint(ChartPalette.TextSecondary),
                TextSize = 11,
                MinLimit = 0
            }
        ];
    }
}
