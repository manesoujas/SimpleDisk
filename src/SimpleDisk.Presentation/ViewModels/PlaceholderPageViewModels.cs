using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Application.Models;

namespace SimpleDisk.Presentation.ViewModels;

public sealed class StorageAnalyzerViewModel : PageViewModelBase
{
    public StorageAnalyzerViewModel()
        : base(
            pageKey: AppPage.StorageAnalyzer,
            title: "Storage Analyzer",
            description: "Understand where disk space goes across internal drives, USB pendrives, and external hard drives.",
            emptyStateTitle: "No Drive Selected for Analysis",
            emptyStateMessage: "Select a fixed or removable drive to inspect folder hierarchies, file category breakdowns, and space distribution.",
            emptyStateHint: "Category charts and virtualized folder explorer arrive in Phase 3.")
    {
    }
}

public sealed class DuplicateFinderViewModel : PageViewModelBase
{
    public DuplicateFinderViewModel()
        : base(
            pageKey: AppPage.DuplicateFinder,
            title: "Duplicate Finder",
            description: "Locate exact duplicate files using size grouping, partial 64 KB hashing, and full SHA-256 verification.",
            emptyStateTitle: "No Duplicate Scan Results Yet",
            emptyStateMessage: "Run a scan to find identical files wasting storage space while automatically skipping zero-byte files and NTFS hard links.",
            emptyStateHint: "Exact duplicate detection pipeline arrives in Phase 4.")
    {
    }
}

public sealed class LargeFilesViewModel : PageViewModelBase
{
    public LargeFilesViewModel()
        : base(
            pageKey: AppPage.LargeFiles,
            title: "Large Files",
            description: "Quickly spot oversized videos, virtual machines, disk images, and archives.",
            emptyStateTitle: "No Large Files Indexed Yet",
            emptyStateMessage: "Scan a drive to list files exceeding your configured size threshold (500 MB by default, configurable in Settings).",
            emptyStateHint: "Large file filtering and sorting arrive in Phase 3.")
    {
    }
}

public sealed class JunkFilesViewModel : PageViewModelBase
{
    public JunkFilesViewModel()
        : base(
            pageKey: AppPage.JunkFiles,
            title: "Junk Files",
            description: "Identify temporary caches, leftover logs, and expendable files with clear safety ratings.",
            emptyStateTitle: "No Junk Candidates Detected Yet",
            emptyStateMessage: "Every detected item includes a plain-English explanation of what created it and why it is Safe, Review, or Caution to remove.",
            emptyStateHint: "Rule-based junk detection arrives in Phase 5.")
    {
    }
}

public sealed class CleanupAssistantViewModel : PageViewModelBase
{
    public CleanupAssistantViewModel()
        : base(
            pageKey: AppPage.CleanupAssistant,
            title: "Cleanup Assistant",
            description: "Preview and execute safe, reversible storage cleanup with explicit confirmation.",
            emptyStateTitle: "Cleanup Queue Is Empty",
            emptyStateMessage: "Run a dry-run preview before any action. Fixed drives use the Windows Recycle Bin; removable drives use a local Quarantine folder on the same volume.",
            emptyStateHint: "Safe cleanup engine, quarantine, and restore arrive in Phase 6.")
    {
    }
}

public sealed partial class ScanHistoryViewModel : PageViewModelBase
{
    private readonly IScanHistoryStore _scanHistoryStore;

    public ScanHistoryViewModel(IScanHistoryStore scanHistoryStore)
        : base(
            pageKey: AppPage.ScanHistory,
            title: "Scan History",
            description: "Review past scan summaries, durations, and status records persisted in SQLite.",
            emptyStateTitle: "Scan Summary Log",
            emptyStateMessage: "Every completed, cancelled, or disconnected scan records a compact summary row in SQLite without storing individual file paths.",
            emptyStateHint: "Scan comparison and trend charts arrive in Phase 7.")
    {
        _scanHistoryStore = scanHistoryStore ?? throw new ArgumentNullException(nameof(scanHistoryStore));
        RecentScans = [];
    }

    public ObservableCollection<ScanHistoryItemViewModel> RecentScans { get; }

    [RelayCommand]
    public async Task LoadHistoryAsync()
    {
        var records = await _scanHistoryStore.GetRecentScansAsync(50).ConfigureAwait(true);
        RecentScans.Clear();
        foreach (var record in records)
        {
            RecentScans.Add(new ScanHistoryItemViewModel(record));
        }
    }
}
