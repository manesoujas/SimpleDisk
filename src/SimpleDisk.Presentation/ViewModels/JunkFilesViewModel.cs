using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Application.Models;
using SimpleDisk.Core.Enums;
using SimpleDisk.Core.Formatting;
using SimpleDisk.Core.Recommendations;

namespace SimpleDisk.Presentation.ViewModels;

public sealed partial class JunkRecommendationItemViewModel : ObservableObject
{
    [ObservableProperty]
    private bool _isExpanded;

    public JunkRecommendationItemViewModel(Recommendation recommendation)
    {
        Recommendation = recommendation ?? throw new ArgumentNullException(nameof(recommendation));
        SampleFiles = recommendation.Files
            .Take(25)
            .Select(f => $"{f.FileName} ({ByteSizeFormatter.Format(f.SizeBytes)}) — {f.FullPath}")
            .ToArray();
    }

    public Recommendation Recommendation { get; }

    public string Title => Recommendation.Title;

    public string Category => Recommendation.Category;

    public string RuleId => Recommendation.RuleId;

    public RiskLevel Risk => Recommendation.Risk;

    public string RiskBadgeText => Recommendation.Risk switch
    {
        RiskLevel.Safe => "SAFE • PRE-SELECTED",
        RiskLevel.Review => "REVIEW • MANUAL OPT-IN",
        RiskLevel.Caution => "CAUTION • CONFIRM REQUIRED",
        _ => Recommendation.Risk.ToString()
    };

    public bool IsSafe => Recommendation.Risk == RiskLevel.Safe;

    public bool IsReview => Recommendation.Risk == RiskLevel.Review;

    public bool IsCaution => Recommendation.Risk == RiskLevel.Caution;

    public string FileCountAndSizeText =>
        $"{Recommendation.Files.Count:N0} item(s) • {ByteSizeFormatter.Format(Recommendation.TotalBytes)} reclaimable";

    public string ReasonText => Recommendation.Reason;

    public string ImpactText => Recommendation.ImpactIfRemoved;

    public string SuggestedActionText => Recommendation.SuggestedAction switch
    {
        SuggestedCleanupAction.MoveToRecycleBin => "Suggested Action: Move to Windows Recycle Bin",
        SuggestedCleanupAction.MoveToQuarantine => "Suggested Action: Move to same-volume .SimpleDisk_Quarantine",
        _ => Recommendation.SuggestedAction.ToString()
    };

    public IReadOnlyList<string> SampleFiles { get; }
}

/// <summary>
/// ViewModel for the Phase 5 Junk Files &amp; Explainable Recommendations page.
/// </summary>
public sealed partial class JunkFilesViewModel : PageViewModelBase
{
    private readonly IScanService _scanService;
    private readonly IRecommendationEngine _recommendationEngine;
    private readonly IDuplicateDetector _duplicateDetector;
    private readonly INavigationService _navigationService;

    [ObservableProperty]
    private bool _hasRecommendations;

    [ObservableProperty]
    private bool _isAnalyzing;

    [ObservableProperty]
    private string _totalJunkBytesText = "0 B";

    [ObservableProperty]
    private string _safeSummaryText = "0 Safe rules (0 B)";

    [ObservableProperty]
    private string _reviewSummaryText = "0 Review rules (0 B)";

    [ObservableProperty]
    private string _cautionSummaryText = "0 Caution rules (0 B)";

    [ObservableProperty]
    private string _statusMessage = "Scan a drive on the Dashboard to evaluate allowlist junk & cache rules.";

    public JunkFilesViewModel(
        IScanService scanService,
        IRecommendationEngine recommendationEngine,
        IDuplicateDetector duplicateDetector,
        INavigationService navigationService)
        : base(
            pageKey: AppPage.JunkFiles,
            title: "Junk Files",
            description: "Identify temporary caches, browser caches, crash dumps, partial downloads, and expendable files with plain-English safety ratings.",
            emptyStateTitle: "No Junk Candidates Detected Yet",
            emptyStateMessage: "Scan a drive or test sandbox folder from the Dashboard, then click 'Analyze Junk & Caches' to evaluate allowlist cleanup rules.",
            emptyStateHint: "Browser cookies, passwords, history, and bookmarks are never touched — only safe rebuildable caches.")
    {
        _scanService = scanService ?? throw new ArgumentNullException(nameof(scanService));
        _recommendationEngine = recommendationEngine ?? throw new ArgumentNullException(nameof(recommendationEngine));
        _duplicateDetector = duplicateDetector ?? throw new ArgumentNullException(nameof(duplicateDetector));
        _navigationService = navigationService ?? throw new ArgumentNullException(nameof(navigationService));

        Recommendations = [];
    }

    public ObservableCollection<JunkRecommendationItemViewModel> Recommendations { get; }

    [RelayCommand]
    public async Task EvaluateJunkRulesAsync()
    {
        if (IsAnalyzing)
        {
            return;
        }

        var session = _scanService.LatestSession;
        if (session is null)
        {
            HasRecommendations = false;
            StatusMessage = "No active scan session. Please scan a drive or folder from the Dashboard first.";
            return;
        }

        IsAnalyzing = true;
        StatusMessage = $"Evaluating junk rules on {session.Drive.DisplayName}...";

        try
        {
        var allRecs = await _recommendationEngine.EvaluateAsync(
            session,
            _duplicateDetector.LatestResult).ConfigureAwait(true);

        Recommendations.Clear();
        foreach (var rec in allRecs)
        {
            Recommendations.Add(new JunkRecommendationItemViewModel(rec));
        }

        HasRecommendations = Recommendations.Count > 0;

        var totalBytes = allRecs.Sum(r => r.TotalBytes);
        var safeRecs = allRecs.Where(r => r.Risk == RiskLevel.Safe).ToArray();
        var reviewRecs = allRecs.Where(r => r.Risk == RiskLevel.Review).ToArray();
        var cautionRecs = allRecs.Where(r => r.Risk == RiskLevel.Caution).ToArray();

        TotalJunkBytesText = ByteSizeFormatter.Format(totalBytes);
        SafeSummaryText = $"{safeRecs.Length} Safe ({ByteSizeFormatter.Format(safeRecs.Sum(r => r.TotalBytes))})";
        ReviewSummaryText = $"{reviewRecs.Length} Review ({ByteSizeFormatter.Format(reviewRecs.Sum(r => r.TotalBytes))})";
        CautionSummaryText = $"{cautionRecs.Length} Caution ({ByteSizeFormatter.Format(cautionRecs.Sum(r => r.TotalBytes))})";

        StatusMessage = HasRecommendations
            ? $"Detected {allRecs.Count} explainable recommendation group(s) ({TotalJunkBytesText} total) on {session.Drive.DisplayName}."
            : $"No junk or expendable files detected on {session.Drive.DisplayName}.";
        }
        finally
        {
            IsAnalyzing = false;
        }
    }

    [RelayCommand]
    private void OpenCleanupAssistant()
    {
        _navigationService.NavigateTo(AppPage.CleanupAssistant);
    }

    [RelayCommand]
    private void GoToDashboard()
    {
        _navigationService.NavigateTo(AppPage.Dashboard);
    }
}
