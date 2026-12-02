using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Application.Models;
using SimpleDisk.Core.Categorization;
using SimpleDisk.Core.Duplicates;
using SimpleDisk.Core.Enums;
using SimpleDisk.Core.Formatting;
using SimpleDisk.Core.Models;

namespace SimpleDisk.Presentation.ViewModels;

public sealed record DuplicateSizePresetItem(string DisplayText, long SizeBytes);

public sealed record DuplicateCategoryFilterItem(string DisplayText, FileCategory? Category);

public sealed partial class DuplicateFileItemViewModel : ObservableObject
{
    private readonly Action<DuplicateFileItemViewModel, bool> _onSelectionChanged;
    private bool _suppressCallback;

    [ObservableProperty]
    private bool _isSelectedForCleanup;

    public DuplicateFileItemViewModel(
        DuplicateFileCandidate candidate,
        string groupId,
        string keeperPath,
        Action<DuplicateFileItemViewModel, bool> onSelectionChanged)
    {
        Candidate = candidate ?? throw new ArgumentNullException(nameof(candidate));
        GroupId = groupId;
        KeeperPath = keeperPath;
        _onSelectionChanged = onSelectionChanged ?? throw new ArgumentNullException(nameof(onSelectionChanged));
    }

    public DuplicateFileCandidate Candidate { get; }

    public string GroupId { get; }

    public string KeeperPath { get; }

    public string Name => Candidate.Name;

    public string FullPath => Candidate.FullPath;

    public string FolderPath => Candidate.FolderPath;

    public long SizeBytes => Candidate.SizeBytes;

    public string FormattedSize => ByteSizeFormatter.Format(Candidate.SizeBytes);

    public string ModifiedLocalText => Candidate.LastModifiedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);

    public bool IsSuggestedKeeper => Candidate.IsSuggestedKeeper;

    public string KeeperReason => Candidate.KeeperReason;

    public bool HasMultipleHardLinks => Candidate.HardLinkCount > 1;

    public string HardLinkBadgeText => $"Hard Links: {Candidate.HardLinkCount}";

    partial void OnIsSelectedForCleanupChanged(bool value)
    {
        if (_suppressCallback)
        {
            return;
        }

        _onSelectionChanged(this, value);
    }

    public void SetSelectionSilently(bool selected)
    {
        _suppressCallback = true;
        try
        {
            IsSelectedForCleanup = selected;
        }
        finally
        {
            _suppressCallback = false;
        }
    }

    [RelayCommand]
    private void OpenContainingFolder()
    {
        try
        {
            if (File.Exists(FullPath))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/select,\"{FullPath}\"",
                    UseShellExecute = true
                });
            }
            else if (Directory.Exists(FolderPath))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"\"{FolderPath}\"",
                    UseShellExecute = true
                });
            }
        }
        catch
        {
            // Ignore shell launch failures
        }
    }
}

public sealed partial class DuplicateGroupViewModel : ObservableObject
{
    private readonly Action<string> _notifyWarning;

    [ObservableProperty]
    private bool _isExpanded = true;

    public DuplicateGroupViewModel(DuplicateGroup group, Action<string> notifyWarning)
    {
        ArgumentNullException.ThrowIfNull(group);
        _notifyWarning = notifyWarning ?? throw new ArgumentNullException(nameof(notifyWarning));

        Group = group;
        Files = new ObservableCollection<DuplicateFileItemViewModel>(
            group.Files.Select(f => new DuplicateFileItemViewModel(
                f,
                group.GroupId,
                group.SuggestedKeeper.FullPath,
                OnFileSelectionChanged)));
    }

    public DuplicateGroup Group { get; }

    public ObservableCollection<DuplicateFileItemViewModel> Files { get; }

    public string HeaderTitle => $"{Group.SuggestedKeeper.Name} ({Files.Count} identical copies)";

    public string FileSizeText => $"{ByteSizeFormatter.Format(Group.FileSizeBytes)} each";

    public string WastedSpaceText => $"Reclaimable: {ByteSizeFormatter.Format(Group.WastedBytes)}";

    public string HashShortText => Group.HashHex.Length >= 16
        ? $"SHA-256: {Group.HashHex[..16]}..."
        : $"SHA-256: {Group.HashHex}";

    public string KeeperSummaryText => Group.SuggestedKeeper.KeeperReason;

    public void SelectAllExceptSuggestedKeeper()
    {
        foreach (var file in Files)
        {
            file.SetSelectionSilently(!file.IsSuggestedKeeper);
        }
    }

    public void ClearSelections()
    {
        foreach (var file in Files)
        {
            file.SetSelectionSilently(false);
        }
    }

    private void OnFileSelectionChanged(DuplicateFileItemViewModel changedItem, bool newValue)
    {
        if (!newValue)
        {
            return;
        }

        var unselectedCount = Files.Count(f => !f.IsSelectedForCleanup);
        if (unselectedCount == 0)
        {
            // Enforce safety rule: never allow selecting every copy in a duplicate group
            changedItem.SetSelectionSilently(false);
            _notifyWarning("Safety rule: At least one copy in every duplicate group must remain unselected so you never lose your last copy.");
        }
    }
}

/// <summary>
/// ViewModel for the Phase 4 Duplicate Finder page.
/// </summary>
public sealed partial class DuplicateFinderViewModel : PageViewModelBase
{
    private readonly IScanService _scanService;
    private readonly IDuplicateDetector _duplicateDetector;
    private readonly ICleanupBasket _cleanupBasket;
    private readonly ISettingsService _settingsService;
    private readonly INavigationService _navigationService;

    [ObservableProperty]
    private bool _isScanning;

    [ObservableProperty]
    private bool _hasResults;

    [ObservableProperty]
    private DuplicateSizePresetItem _selectedSizePreset;

    [ObservableProperty]
    private DuplicateCategoryFilterItem _selectedCategoryFilter;

    [ObservableProperty]
    private bool _verifyFirstMatchByteByByte;

    [ObservableProperty]
    private string _stageStatusText = "Ready to run multi-stage duplicate detection.";

    [ObservableProperty]
    private string _stageCountersText = string.Empty;

    [ObservableProperty]
    private string _funnelSummaryText = "Scan a drive first, then click 'Run Duplicate Scan' to execute size grouping, hard-link collapse, 64 KB head/tail hashing, and full SHA-256 verification.";

    [ObservableProperty]
    private string _groupsCountText = "0";

    [ObservableProperty]
    private string _duplicateFilesCountText = "0";

    [ObservableProperty]
    private string _reclaimableSpaceText = "0 B";

    [ObservableProperty]
    private string _cacheAndHardLinksText = "0 cache hits • 0 hard links collapsed";

    [ObservableProperty]
    private string _feedbackMessage = string.Empty;

    public DuplicateFinderViewModel(
        IScanService scanService,
        IDuplicateDetector duplicateDetector,
        ICleanupBasket cleanupBasket,
        ISettingsService settingsService,
        INavigationService navigationService)
        : base(
            pageKey: AppPage.DuplicateFinder,
            title: "Duplicate Finder",
            description: "Locate exact duplicate files using size grouping, NTFS hard-link filtering, partial 64 KB hashing, and full SHA-256 verification.",
            emptyStateTitle: "No Duplicate Scan Results Yet",
            emptyStateMessage: "Run a duplicate scan on the currently indexed drive to find identical files wasting space. Zero-byte files, protected system folders, and NTFS hard links are automatically excluded.",
            emptyStateHint: "Every group highlights a Suggested Keeper with a clear explanation and prevents selecting all copies.")
    {
        _scanService = scanService ?? throw new ArgumentNullException(nameof(scanService));
        _duplicateDetector = duplicateDetector ?? throw new ArgumentNullException(nameof(duplicateDetector));
        _cleanupBasket = cleanupBasket ?? throw new ArgumentNullException(nameof(cleanupBasket));
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _navigationService = navigationService ?? throw new ArgumentNullException(nameof(navigationService));

        SizePresets =
        [
            new DuplicateSizePresetItem("1 KB+", 1024L),
            new DuplicateSizePresetItem("100 KB+ (Default)", 100L * 1024L),
            new DuplicateSizePresetItem("1 MB+", 1024L * 1024L),
            new DuplicateSizePresetItem("10 MB+", 10L * 1024L * 1024L),
            new DuplicateSizePresetItem("100 MB+", 100L * 1024L * 1024L)
        ];
        _selectedSizePreset = SizePresets[1];

        var categories = new List<DuplicateCategoryFilterItem>
        {
            new("All Categories", null)
        };
        foreach (var cat in Enum.GetValues<FileCategory>())
        {
            categories.Add(new DuplicateCategoryFilterItem(FileCategoryMap.GetDisplayName(cat), cat));
        }
        CategoryFilters = categories;
        _selectedCategoryFilter = CategoryFilters[0];

        Groups = [];
    }

    public IReadOnlyList<DuplicateSizePresetItem> SizePresets { get; }

    public IReadOnlyList<DuplicateCategoryFilterItem> CategoryFilters { get; }

    public ObservableCollection<DuplicateGroupViewModel> Groups { get; }

    [RelayCommand]
    public async Task InitializeAsync()
    {
        var settings = await _settingsService.GetSettingsAsync().ConfigureAwait(true);
        var targetBytes = settings.DuplicateMinSizeKb * 1024L;
        var matchingPreset = SizePresets.FirstOrDefault(p => p.SizeBytes == targetBytes);
        if (matchingPreset is not null)
        {
            SelectedSizePreset = matchingPreset;
        }

        // If a previous scan result already exists, display it without re-scanning.
        // Do NOT auto-start a new scan — duplicate scans are slow (SHA-256 hashing) and should
        // only run when the user explicitly clicks 'Run Duplicate Scan'.
        if (_duplicateDetector.LatestResult is not null && Groups.Count == 0)
        {
            ApplyResult(_duplicateDetector.LatestResult);
        }
        else if (Groups.Count == 0)
        {
            var hasSession = _scanService.LatestSession is not null;
            FeedbackMessage = hasSession
                ? "Drive scan indexed. Click 'Run Duplicate Scan' to start the multi-stage duplicate detection pipeline."
                : "Please scan a drive or folder on the Dashboard first, then click 'Run Duplicate Scan'.";
        }
    }

    [RelayCommand]
    public async Task StartDuplicateScanAsync()
    {
        if (IsScanning)
        {
            return;
        }

        var session = _scanService.LatestSession;
        if (session is null)
        {
            FeedbackMessage = "Please scan a drive or folder on the Dashboard first before running Duplicate Finder.";
            return;
        }

        IsScanning = true;
        FeedbackMessage = string.Empty;
        StageStatusText = "Starting duplicate scan pipeline...";
        StageCountersText = "Preparing candidates...";

        var options = new DuplicateScanOptions(
            MinFileSizeBytes: SelectedSizePreset.SizeBytes,
            CategoryFilter: SelectedCategoryFilter.Category,
            VerifyFirstMatchByteByByte: VerifyFirstMatchByteByByte,
            UseHashCache: true);

        var progress = new Progress<DuplicateScanProgressDto>(dto =>
        {
            StageStatusText = dto.StageName;
            StageCountersText = $"{dto.FilesProcessed:N0} / {dto.TotalCandidates:N0} • {ByteSizeFormatter.Format(dto.BytesHashed)} hashed • {dto.Elapsed.TotalSeconds:F1} s";
        });

        try
        {
            var result = await _duplicateDetector.FindDuplicatesAsync(session, options, progress).ConfigureAwait(true);
            ApplyResult(result);
        }
        catch (OperationCanceledException)
        {
            StageStatusText = "Duplicate scan cancelled by user.";
            FeedbackMessage = "Duplicate scan was cancelled.";
        }
        finally
        {
            IsScanning = false;
        }
    }

    [RelayCommand]
    private void CancelDuplicateScan()
    {
        if (IsScanning)
        {
            _duplicateDetector.CancelCurrentScan();
        }
    }

    [RelayCommand]
    private void SelectAllNonKeepers()
    {
        foreach (var group in Groups)
        {
            group.SelectAllExceptSuggestedKeeper();
        }

        var selectedCount = Groups.Sum(g => g.Files.Count(f => f.IsSelectedForCleanup));
        FeedbackMessage = $"Selected {selectedCount:N0} duplicate file(s) while preserving 1 Suggested Keeper in every group.";
    }

    [RelayCommand]
    private void ClearAllSelections()
    {
        foreach (var group in Groups)
        {
            group.ClearSelections();
        }

        FeedbackMessage = "Cleared all duplicate selections.";
    }

    [RelayCommand]
    private void SendSelectedToCleanup()
    {
        var added = 0;
        long addedBytes = 0;

        foreach (var group in Groups)
        {
            foreach (var file in group.Files.Where(f => f.IsSelectedForCleanup))
            {
                _cleanupBasket.AddOrUpdate(new CleanupBasketItem(
                    FullPath: file.FullPath,
                    FileName: file.Name,
                    FolderPath: file.FolderPath,
                    SizeBytes: file.SizeBytes,
                    LastModifiedUtc: file.Candidate.LastModifiedUtc,
                    SourceTag: "Duplicate Finder"));
                added++;
                addedBytes += file.SizeBytes;
            }
        }

        if (added == 0)
        {
            FeedbackMessage = "Select one or more duplicate copies (or click 'Auto-Select Redundant Copies') before sending to Cleanup Assistant.";
            return;
        }

        FeedbackMessage = $"Added {added:N0} duplicate file(s) ({ByteSizeFormatter.Format(addedBytes)}) to Cleanup Assistant.";
        _navigationService.NavigateTo(AppPage.CleanupAssistant);
    }

    [RelayCommand]
    private void GoToDashboard()
    {
        _navigationService.NavigateTo(AppPage.Dashboard);
    }

    private void ApplyResult(DuplicateScanResult result)
    {
        Groups.Clear();
        foreach (var group in result.Groups)
        {
            var vm = new DuplicateGroupViewModel(group, msg => FeedbackMessage = msg);
            vm.SelectAllExceptSuggestedKeeper();
            Groups.Add(vm);
        }

        HasResults = Groups.Count > 0;
        GroupsCountText = $"{result.Groups.Count:N0}";
        DuplicateFilesCountText = $"{result.TotalDuplicateFiles:N0}";
        ReclaimableSpaceText = ByteSizeFormatter.Format(result.TotalReclaimableBytes);
        CacheAndHardLinksText = $"{result.CacheHitsCount:N0} cache hits • {result.HardLinksCollapsedCount:N0} hard links skipped";
        FunnelSummaryText =
            $"Pipeline reduction: {result.InitialCandidatesCount:N0} candidates → {result.SizeMatchedCount:N0} size-matched → " +
            $"{result.PartialHashMatchedCount:N0} partial-hash matched → {result.FullHashMatchedCount:N0} SHA-256 verified duplicates in {result.Duration.TotalSeconds:F2} s.";
        StageStatusText = $"Completed in {result.Duration.TotalSeconds:F2} s — {result.Groups.Count:N0} duplicate group(s) found.";
        StageCountersText = $"{result.CacheHitsCount:N0} SQLite hash cache hits";

        if (Groups.Count == 0)
        {
            FeedbackMessage = "No duplicate files matching the current size/category filter were found on this volume.";
        }
        else
        {
            FeedbackMessage = $"Found {result.Groups.Count:N0} duplicate group(s) ({ByteSizeFormatter.Format(result.TotalReclaimableBytes)} reclaimable). Redundant copies are pre-selected while every keeper remains unselected.";
        }
    }
}
