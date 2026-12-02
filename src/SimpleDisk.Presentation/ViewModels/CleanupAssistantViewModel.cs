using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Application.Models;
using SimpleDisk.Core.Cleanup;
using SimpleDisk.Core.Entities;
using SimpleDisk.Core.Enums;
using SimpleDisk.Core.Formatting;
using SimpleDisk.Core.Recommendations;

namespace SimpleDisk.Presentation.ViewModels;

public sealed partial class CleanupFileItemViewModel : ObservableObject
{
    private readonly Action _onChanged;
    private bool _suppressCallback;

    [ObservableProperty]
    private bool _isSelected;

    public CleanupFileItemViewModel(RecommendationFileItem item, bool isSelected, Action onChanged)
    {
        Item = item ?? throw new ArgumentNullException(nameof(item));
        _isSelected = isSelected;
        _onChanged = onChanged ?? throw new ArgumentNullException(nameof(onChanged));
    }

    public RecommendationFileItem Item { get; }

    public string FullPath => Item.FullPath;

    public string Name => Item.FileName;

    public long SizeBytes => Item.SizeBytes;

    public string FormattedSize => ByteSizeFormatter.Format(Item.SizeBytes);

    partial void OnIsSelectedChanged(bool value)
    {
        if (_suppressCallback)
        {
            return;
        }

        _onChanged();
    }

    public void SetSilently(bool selected)
    {
        _suppressCallback = true;
        try
        {
            IsSelected = selected;
        }
        finally
        {
            _suppressCallback = false;
        }
    }
}

public sealed partial class CleanupRecommendationCardViewModel : ObservableObject
{
    private readonly Action _onSelectionUpdated;

    [ObservableProperty]
    private bool _isGroupSelected;

    [ObservableProperty]
    private bool _isExpanded;

    [ObservableProperty]
    private bool _showWhyDetails = true;

    public CleanupRecommendationCardViewModel(Recommendation recommendation, Action onSelectionUpdated)
    {
        Recommendation = recommendation ?? throw new ArgumentNullException(nameof(recommendation));
        _onSelectionUpdated = onSelectionUpdated ?? throw new ArgumentNullException(nameof(onSelectionUpdated));

        // Safety invariant: ONLY RiskLevel.Safe with PreselectedByDefault is checked initially
        var initialChecked = recommendation.Risk == RiskLevel.Safe && recommendation.PreselectedByDefault;
        _isGroupSelected = initialChecked;

        Files = new ObservableCollection<CleanupFileItemViewModel>(
            recommendation.Files.Select(f => new CleanupFileItemViewModel(f, initialChecked, OnChildSelectionChanged)));
    }

    public Recommendation Recommendation { get; }

    public ObservableCollection<CleanupFileItemViewModel> Files { get; }

    public string Title => Recommendation.Title;

    public string Category => Recommendation.Category;

    public string RuleId => Recommendation.RuleId;

    public RiskLevel Risk => Recommendation.Risk;

    public bool IsSafe => Recommendation.Risk == RiskLevel.Safe;

    public bool IsReview => Recommendation.Risk == RiskLevel.Review;

    public bool IsCaution => Recommendation.Risk == RiskLevel.Caution;

    public string RiskBadgeText => Recommendation.Risk switch
    {
        RiskLevel.Safe => "SAFE • PRE-SELECTED",
        RiskLevel.Review => "REVIEW • MANUAL OPT-IN",
        RiskLevel.Caution => "CAUTION • CONFIRM REQUIRED",
        _ => Recommendation.Risk.ToString()
    };

    public string Reason => Recommendation.Reason;

    public string ImpactIfRemoved => Recommendation.ImpactIfRemoved;

    public string SummaryStatsText =>
        $"{Files.Count(f => f.IsSelected):N0} / {Files.Count:N0} selected • {ByteSizeFormatter.Format(SelectedBytes)} of {ByteSizeFormatter.Format(Recommendation.TotalBytes)}";

    public long SelectedBytes => Files.Where(f => f.IsSelected).Sum(f => f.SizeBytes);

    partial void OnIsGroupSelectedChanged(bool value)
    {
        foreach (var file in Files)
        {
            file.SetSilently(value);
        }

        OnPropertyChanged(nameof(SummaryStatsText));
        OnPropertyChanged(nameof(SelectedBytes));
        _onSelectionUpdated();
    }

    private void OnChildSelectionChanged()
    {
        OnPropertyChanged(nameof(SummaryStatsText));
        OnPropertyChanged(nameof(SelectedBytes));
        _onSelectionUpdated();
    }
}

public sealed class QuarantineRowViewModel
{
    public QuarantineRowViewModel(QuarantineItem item)
    {
        Item = item ?? throw new ArgumentNullException(nameof(item));
    }

    public QuarantineItem Item { get; }

    public Guid Id => Item.Id;

    public string FileName => Path.GetFileName(Item.OriginalPath);

    public string OriginalPath => Item.OriginalPath;

    public string QuarantinePath => Item.QuarantinePath;

    public string FormattedSize => ByteSizeFormatter.Format(Item.SizeBytes);

    public string CreatedLocalText => Item.CreatedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    public string RuleAndReasonText => $"{Item.RuleId} — {Item.Reason}";
}

/// <summary>
/// ViewModel for the Phase 6 Safe Cleanup Assistant, Dry-Run Preview, Execution, and Quarantine Restore/Purge.
/// </summary>
public sealed partial class CleanupAssistantViewModel : PageViewModelBase
{
    private readonly IScanService _scanService;
    private readonly IRecommendationEngine _recommendationEngine;
    private readonly IDuplicateDetector _duplicateDetector;
    private readonly ICleanupExecutor _cleanupExecutor;
    private readonly IQuarantineStore _quarantineStore;
    private readonly ISettingsService _settingsService;
    private readonly INavigationService _navigationService;

    private IReadOnlyList<Recommendation> _currentRecommendations = [];

    [ObservableProperty]
    private bool _hasRecommendations;

    [ObservableProperty]
    private bool _hasQuarantineItems;

    [ObservableProperty]
    private bool _hasExecutionReport;

    [ObservableProperty]
    private bool _isExecuting;

    [ObservableProperty]
    private bool _isDryRun = true;

    [ObservableProperty]
    private bool _cautionConfirmed;

    [ObservableProperty]
    private bool _requiresCautionConfirmation;

    [ObservableProperty]
    private bool _allowPermanentDeleteSetting;

    [ObservableProperty]
    private bool _usePermanentDelete;

    [ObservableProperty]
    private string _permanentDeleteConfirmationText = string.Empty;

    [ObservableProperty]
    private string _selectedReclaimableText = "0 B";

    [ObservableProperty]
    private string _selectedCountsByRiskText = "0 Safe • 0 Review • 0 Caution";

    [ObservableProperty]
    private string _targetModeText = "Windows Recycle Bin (Reversible)";

    [ObservableProperty]
    private string _primaryActionButtonText = "Run Dry-Run Preview (No Files Modified)";

    [ObservableProperty]
    private string _reportTitleText = string.Empty;

    [ObservableProperty]
    private string _reportSummaryText = string.Empty;

    [ObservableProperty]
    private string _statusMessage = "Dry-Run Preview is enabled by default so you can inspect every outcome before moving any file.";

    public CleanupAssistantViewModel(
        IScanService scanService,
        IRecommendationEngine recommendationEngine,
        IDuplicateDetector duplicateDetector,
        ICleanupExecutor cleanupExecutor,
        IQuarantineStore quarantineStore,
        ISettingsService settingsService,
        INavigationService navigationService)
        : base(
            pageKey: AppPage.CleanupAssistant,
            title: "Cleanup Assistant",
            description: "Preview and execute reversible storage cleanup through a single verified safety choke-point.",
            emptyStateTitle: "Cleanup Queue Is Ready",
            emptyStateMessage: "Scan a drive on the Dashboard or add items from Large Files / Duplicate Finder. Fixed drives use the Windows Recycle Bin; removable drives use a same-volume .SimpleDisk_Quarantine folder.",
            emptyStateHint: "Protected system paths are blocked at plan build and pre-flight verification.")
    {
        _scanService = scanService ?? throw new ArgumentNullException(nameof(scanService));
        _recommendationEngine = recommendationEngine ?? throw new ArgumentNullException(nameof(recommendationEngine));
        _duplicateDetector = duplicateDetector ?? throw new ArgumentNullException(nameof(duplicateDetector));
        _cleanupExecutor = cleanupExecutor ?? throw new ArgumentNullException(nameof(cleanupExecutor));
        _quarantineStore = quarantineStore ?? throw new ArgumentNullException(nameof(quarantineStore));
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _navigationService = navigationService ?? throw new ArgumentNullException(nameof(navigationService));

        RecommendationCards = [];
        QuarantineItems = [];
        RecentOutcomeLines = [];
    }

    public ObservableCollection<CleanupRecommendationCardViewModel> RecommendationCards { get; }

    public ObservableCollection<QuarantineRowViewModel> QuarantineItems { get; }

    public ObservableCollection<string> RecentOutcomeLines { get; }

    partial void OnIsDryRunChanged(bool value)
    {
        UpdatePrimaryButtonLabel();
    }

    partial void OnUsePermanentDeleteChanged(bool value)
    {
        UpdatePrimaryButtonLabel();
    }

    [RelayCommand]
    public async Task LoadCleanupAssistantAsync()
    {
        var settings = await _settingsService.GetSettingsAsync().ConfigureAwait(true);
        IsDryRun = settings.AlwaysPreviewDryRunFirst;
        AllowPermanentDeleteSetting = settings.AllowPermanentDelete;
        if (!AllowPermanentDeleteSetting)
        {
            UsePermanentDelete = false;
        }

        await RefreshQuarantineListAsync().ConfigureAwait(true);

        var session = _scanService.LatestSession;
        if (session is null)
        {
            HasRecommendations = false;
            TargetModeText = "Scan a drive first";
            UpdateSelectionMetrics();
            return;
        }

        var drive = session.Drive;
        if (!drive.IsWritable || drive.IsReadOnly || drive.IsLocked)
        {
            TargetModeText = "Analyze Only (Read-Only / Locked Volume)";
        }
        else if (drive.Kind is DriveKind.Removable or DriveKind.External || !drive.HasRecycleBin)
        {
            TargetModeText = $"Same-Volume Quarantine ({Path.Combine(drive.RootPath, ".SimpleDisk_Quarantine")})";
        }
        else
        {
            TargetModeText = "Windows Recycle Bin (Reversible)";
        }

        _currentRecommendations = await _recommendationEngine.EvaluateAsync(
            session,
            _duplicateDetector.LatestResult).ConfigureAwait(true);

        RecommendationCards.Clear();
        foreach (var rec in _currentRecommendations)
        {
            RecommendationCards.Add(new CleanupRecommendationCardViewModel(rec, UpdateSelectionMetrics));
        }

        HasRecommendations = RecommendationCards.Count > 0;
        UpdateSelectionMetrics();
    }

    [RelayCommand]
    public async Task ExecuteCleanupOrDryRunAsync()
    {
        if (IsExecuting)
        {
            return;
        }

        var session = _scanService.LatestSession;
        if (session is null)
        {
            StatusMessage = "Please scan a drive on the Dashboard before running Cleanup Assistant.";
            return;
        }

        var selectedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var card in RecommendationCards)
        {
            foreach (var file in card.Files.Where(f => f.IsSelected))
            {
                selectedPaths.Add(file.FullPath);
            }
        }

        if (selectedPaths.Count == 0)
        {
            StatusMessage = "Select at least one item to preview or clean.";
            return;
        }

        if (RequiresCautionConfirmation && !CautionConfirmed)
        {
            StatusMessage = "Caution-level items are selected. Please check 'I have reviewed and confirm Caution-level items' before proceeding.";
            return;
        }

        IsExecuting = true;
        try
        {
            var plan = _cleanupExecutor.BuildPlan(
                session.Drive,
                _currentRecommendations,
                selectedPaths,
                IsDryRun,
                UsePermanentDelete && AllowPermanentDeleteSetting);

            plan.ConfirmByUser(
                confirmCautionItems: CautionConfirmed || !RequiresCautionConfirmation,
                permanentDeleteConfirmationText: UsePermanentDelete ? PermanentDeleteConfirmationText : null);

            var progress = new Progress<(int Processed, int Total, string CurrentPath)>(p =>
            {
                StatusMessage = $"{(IsDryRun ? "Dry-Run" : "Cleaning")} ({p.Processed}/{p.Total}): {p.CurrentPath}";
            });

            var report = await _cleanupExecutor.ExecutePlanAsync(plan, progress).ConfigureAwait(true);

            HasExecutionReport = true;
            ReportTitleText = report.IsDryRun
                ? $"Dry-Run Preview Complete — {ByteSizeFormatter.Format(report.BytesReclaimed)} would be reclaimed"
                : $"Cleanup Execution Complete — {ByteSizeFormatter.Format(report.BytesReclaimed)} reclaimed";

            ReportSummaryText =
                $"Succeeded: {report.SucceededCount:N0} • Skipped (Pre-flight/Safety): {report.SkippedCount:N0} • Failed: {report.FailedCount:N0}";

            RecentOutcomeLines.Clear();
            foreach (var res in report.ItemResults.Take(40))
            {
                RecentOutcomeLines.Add($"[{res.Outcome}] {Path.GetFileName(res.FullPath)} ({ByteSizeFormatter.Format(res.SizeBytes)}) — {res.Message}");
            }

            if (report.IsDryRun)
            {
                // Keep IsDryRun = true — the user must explicitly uncheck it to proceed to live execution.
                // Auto-switching to live mode after a dry-run is a footgun: the next button press
                // would immediately delete/quarantine files without further confirmation.
                StatusMessage = "Dry-Run Preview complete — no files modified. Uncheck 'Dry-Run Preview Mode' above, then click the button again to execute the confirmed plan.";
            }
            else
            {
                StatusMessage = $"Cleanup finished: {report.SucceededCount:N0} item(s) processed ({ByteSizeFormatter.Format(report.BytesReclaimed)}).";
                await RefreshQuarantineListAsync().ConfigureAwait(true);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            StatusMessage = $"Safety check blocked execution: {ex.Message}";
        }
        finally
        {
            IsExecuting = false;
        }
    }

    [RelayCommand]
    public async Task RestoreQuarantineItemAsync(QuarantineRowViewModel? row)
    {
        if (row is null)
        {
            return;
        }

        try
        {
            var restoredPath = await _cleanupExecutor.RestoreQuarantineItemAsync(row.Id).ConfigureAwait(true);
            StatusMessage = $"Restored '{row.FileName}' to '{restoredPath}'.";
            await RefreshQuarantineListAsync().ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            StatusMessage = $"Restore failed: {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task PurgeQuarantineItemAsync(QuarantineRowViewModel? row)
    {
        if (row is null)
        {
            return;
        }

        try
        {
            await _cleanupExecutor.PurgeQuarantineItemAsync(row.Id).ConfigureAwait(true);
            StatusMessage = $"Permanently purged quarantined item '{row.FileName}'.";
            await RefreshQuarantineListAsync().ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            StatusMessage = $"Purge failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private void GoToDashboard()
    {
        _navigationService.NavigateTo(AppPage.Dashboard);
    }

    private async Task RefreshQuarantineListAsync()
    {
        var items = await _quarantineStore.GetActiveQuarantineItemsAsync().ConfigureAwait(true);
        QuarantineItems.Clear();
        foreach (var item in items)
        {
            QuarantineItems.Add(new QuarantineRowViewModel(item));
        }

        HasQuarantineItems = QuarantineItems.Count > 0;
    }

    private void UpdateSelectionMetrics()
    {
        long totalBytes = 0;
        var safeCount = 0;
        var reviewCount = 0;
        var cautionCount = 0;

        foreach (var card in RecommendationCards)
        {
            var selectedInCard = card.Files.Where(f => f.IsSelected).ToArray();
            if (selectedInCard.Length == 0)
            {
                continue;
            }

            totalBytes += selectedInCard.Sum(f => f.SizeBytes);
            switch (card.Risk)
            {
                case RiskLevel.Safe:
                    safeCount += selectedInCard.Length;
                    break;
                case RiskLevel.Review:
                    reviewCount += selectedInCard.Length;
                    break;
                case RiskLevel.Caution:
                    cautionCount += selectedInCard.Length;
                    break;
            }
        }

        SelectedReclaimableText = ByteSizeFormatter.Format(totalBytes);
        SelectedCountsByRiskText = $"{safeCount:N0} Safe • {reviewCount:N0} Review • {cautionCount:N0} Caution";
        RequiresCautionConfirmation = cautionCount > 0;
        UpdatePrimaryButtonLabel();
    }

    private void UpdatePrimaryButtonLabel()
    {
        if (IsDryRun)
        {
            PrimaryActionButtonText = "Run Dry-Run Preview (No Files Modified)";
        }
        else if (UsePermanentDelete && AllowPermanentDeleteSetting)
        {
            PrimaryActionButtonText = "Execute Permanent Delete (Irreversible)";
        }
        else
        {
            PrimaryActionButtonText = "Execute Confirmed Cleanup Plan";
        }
    }
}
