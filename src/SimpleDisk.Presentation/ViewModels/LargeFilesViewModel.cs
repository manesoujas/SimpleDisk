using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Application.Models;
using SimpleDisk.Core.Analysis;
using SimpleDisk.Core.Categorization;
using SimpleDisk.Core.Enums;
using SimpleDisk.Core.Formatting;
using SimpleDisk.Core.Models;

namespace SimpleDisk.Presentation.ViewModels;

public sealed record CategoryFilterOption(string DisplayName, FileCategory? Category);

/// <summary>
/// Represents a single row in the virtualized Large Files DataGrid.
/// </summary>
public sealed partial class LargeFileRowViewModel : ObservableObject
{
    private readonly Action<LargeFileRowViewModel, bool> _onBasketToggled;

    [ObservableProperty]
    private bool _isInBasket;

    public LargeFileRowViewModel(
        LargeFileEntry entry,
        bool isInitiallyInBasket,
        Action<LargeFileRowViewModel, bool> onBasketToggled)
    {
        Entry = entry ?? throw new ArgumentNullException(nameof(entry));
        _onBasketToggled = onBasketToggled ?? throw new ArgumentNullException(nameof(onBasketToggled));
        _isInBasket = isInitiallyInBasket;

        FormattedSize = ByteSizeFormatter.Format(entry.SizeBytes);
        ModifiedDateText = entry.LastModifiedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        AgeText = entry.AgeDays == 0 ? "Today" : $"{entry.AgeDays:N0} d";
    }

    public LargeFileEntry Entry { get; }

    public string Name => Entry.Name;

    public string FolderPath => Entry.FolderPath;

    public string FullPath => Entry.FullPath;

    public long SizeBytes => Entry.SizeBytes;

    public string FormattedSize { get; }

    public string CategoryDisplayName => Entry.CategoryDisplayName;

    public string ModifiedDateText { get; }

    public int AgeDays => Entry.AgeDays;

    public string AgeText { get; }

    partial void OnIsInBasketChanged(bool value)
    {
        _onBasketToggled(this, value);
    }
}

/// <summary>
/// ViewModel for the Large Files page with threshold/category/search filters, sorting,
/// row actions, and Cleanup Basket integration.
/// </summary>
public sealed partial class LargeFilesViewModel : PageViewModelBase
{
    private readonly IScanService _scanService;
    private readonly IStorageAnalyzer _storageAnalyzer;
    private readonly ISettingsService _settingsService;
    private readonly ICleanupBasket _cleanupBasket;
    private readonly INavigationService _navigationService;
    private readonly ILogger<LargeFilesViewModel> _logger;
    private bool _thresholdInitialized;

    [ObservableProperty]
    private bool _hasScanData;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private int _thresholdMb = 500;

    [ObservableProperty]
    private CategoryFilterOption _selectedCategoryOption;

    [ObservableProperty]
    private string _searchQuery = string.Empty;

    [ObservableProperty]
    private string _selectedSortOrder = "Size (Largest first)";

    [ObservableProperty]
    private string _resultSummaryText = "0 files matching threshold";

    [ObservableProperty]
    private string _basketSummaryText = "Cleanup Basket: 0 files (0 B)";

    [ObservableProperty]
    private string _selectedFilePropertiesText = "Select a file row and click 'Properties' to inspect full metadata.";

    [ObservableProperty]
    private LargeFileRowViewModel? _selectedRow;

    public LargeFilesViewModel(
        IScanService scanService,
        IStorageAnalyzer storageAnalyzer,
        ISettingsService settingsService,
        ICleanupBasket cleanupBasket,
        INavigationService navigationService,
        ILogger<LargeFilesViewModel> logger)
        : base(
            pageKey: AppPage.LargeFiles,
            title: "Large Files",
            description: "Locate oversized videos, virtual machines, disk images, and archives across your scanned drive.",
            emptyStateTitle: "Scan a Drive First",
            emptyStateMessage: "Run a drive or folder scan on the Dashboard to inspect large files exceeding your size threshold.",
            emptyStateHint: "You can mark files for the Cleanup Basket here; no files are deleted without confirmation in Cleanup Assistant.")
    {
        _scanService = scanService ?? throw new ArgumentNullException(nameof(scanService));
        _storageAnalyzer = storageAnalyzer ?? throw new ArgumentNullException(nameof(storageAnalyzer));
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _cleanupBasket = cleanupBasket ?? throw new ArgumentNullException(nameof(cleanupBasket));
        _navigationService = navigationService ?? throw new ArgumentNullException(nameof(navigationService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        CategoryOptions =
        [
            new CategoryFilterOption("All Categories", null),
            .. Enum.GetValues<FileCategory>().Select(c => new CategoryFilterOption(FileCategoryMap.GetDisplayName(c), c))
        ];
        _selectedCategoryOption = CategoryOptions[0];

        SortOptions =
        [
            "Size (Largest first)",
            "Size (Smallest first)",
            "Age (Oldest first)",
            "Age (Newest first)",
            "Name (A–Z)"
        ];

        Files = [];

        _cleanupBasket.BasketChanged += (_, _) => UpdateBasketSummary();
        _scanService.ScanCompleted += (_, _) =>
        {
            var app = System.Windows.Application.Current;
            if (app?.Dispatcher is not null)
            {
                _ = app.Dispatcher.InvokeAsync(async () =>
                {
                    try
                    {
                        await LoadLargeFilesAsync().ConfigureAwait(true);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Failed to reload Large Files after scan completed.");
                    }
                });
            }
        };
    }

    public IReadOnlyList<CategoryFilterOption> CategoryOptions { get; }

    public IReadOnlyList<string> SortOptions { get; }

    public ObservableCollection<LargeFileRowViewModel> Files { get; }

    [RelayCommand]
    public async Task LoadLargeFilesAsync()
    {
        if (!_thresholdInitialized)
        {
            var settings = await _settingsService.GetSettingsAsync().ConfigureAwait(true);
            ThresholdMb = settings.LargeFileThresholdMb;
            _thresholdInitialized = true;
        }

        UpdateBasketSummary();

        var session = _scanService.LatestSession;
        if (session is null)
        {
            HasScanData = false;
            Files.Clear();
            return;
        }

        HasScanData = true;
        IsLoading = true;

        try
        {
            var minBytes = Math.Max(0L, (long)ThresholdMb * 1024L * 1024L);
            var entries = await _storageAnalyzer.QueryLargeFilesAsync(
                session,
                minBytes,
                SelectedCategoryOption?.Category,
                SearchQuery).ConfigureAwait(true);

            var sorted = ApplySorting(entries, SelectedSortOrder);

            Files.Clear();
            long totalMatchingBytes = 0;
            foreach (var entry in sorted)
            {
                totalMatchingBytes += entry.SizeBytes;
                var inBasket = _cleanupBasket.Contains(entry.FullPath);
                Files.Add(new LargeFileRowViewModel(entry, inBasket, OnRowBasketToggled));
            }

            ResultSummaryText =
                $"{Files.Count:N0} file(s) ≥ {ThresholdMb} MB ({ByteSizeFormatter.Format(totalMatchingBytes)} total)";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public async Task SetQuickThresholdAsync(string? thresholdMbString)
    {
        if (int.TryParse(thresholdMbString, NumberStyles.Integer, CultureInfo.InvariantCulture, out var mb) && mb >= 0)
        {
            ThresholdMb = mb;
            await LoadLargeFilesAsync().ConfigureAwait(true);
        }
    }

    [RelayCommand]
    private void GoToDashboard()
    {
        _navigationService.NavigateTo(AppPage.Dashboard);
    }

    [RelayCommand]
    private void OpenContainingFolder(LargeFileRowViewModel? row)
    {
        var target = row ?? SelectedRow;
        if (target is null || string.IsNullOrWhiteSpace(target.FullPath))
        {
            return;
        }

        if (File.Exists(target.FullPath))
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{target.FullPath}\"")
            {
                UseShellExecute = true
            });
        }
        else if (Directory.Exists(target.FolderPath))
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{target.FolderPath}\"")
            {
                UseShellExecute = true
            });
        }
    }

    [RelayCommand]
    private void CopyFilePath(LargeFileRowViewModel? row)
    {
        var target = row ?? SelectedRow;
        if (target is null || string.IsNullOrWhiteSpace(target.FullPath))
        {
            return;
        }

        Clipboard.SetText(target.FullPath);
    }

    [RelayCommand]
    private void ShowFileProperties(LargeFileRowViewModel? row)
    {
        var target = row ?? SelectedRow;
        if (target is null)
        {
            return;
        }

        var e = target.Entry;
        SelectedFilePropertiesText =
            $"File: {e.Name} | Size: {ByteSizeFormatter.Format(e.SizeBytes)} ({e.SizeBytes:N0} bytes) | Category: {e.CategoryDisplayName} | Modified: {e.LastModifiedUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss} ({e.AgeDays} days ago) | Path: {e.FullPath}";
    }

    [RelayCommand]
    private void ClearBasket()
    {
        _cleanupBasket.Clear();
        foreach (var row in Files)
        {
            row.IsInBasket = false;
        }

        UpdateBasketSummary();
    }

    private void OnRowBasketToggled(LargeFileRowViewModel row, bool isChecked)
    {
        if (isChecked)
        {
            _cleanupBasket.AddOrUpdate(new CleanupBasketItem(
                FullPath: row.FullPath,
                FileName: row.Name,
                FolderPath: row.FolderPath,
                SizeBytes: row.SizeBytes,
                LastModifiedUtc: row.Entry.LastModifiedUtc,
                SourceTag: "LargeFiles"));
        }
        else
        {
            _cleanupBasket.Remove(row.FullPath);
        }

        UpdateBasketSummary();
    }

    private void UpdateBasketSummary()
    {
        BasketSummaryText =
            $"Cleanup Basket: {_cleanupBasket.Count:N0} file(s) ({ByteSizeFormatter.Format(_cleanupBasket.TotalBytes)})";
    }

    private static IEnumerable<LargeFileEntry> ApplySorting(IReadOnlyList<LargeFileEntry> entries, string sortOrder)
    {
        return sortOrder switch
        {
            "Size (Smallest first)" => entries.OrderBy(e => e.SizeBytes),
            "Age (Oldest first)" => entries.OrderByDescending(e => e.AgeDays),
            "Age (Newest first)" => entries.OrderBy(e => e.AgeDays),
            "Name (A–Z)" => entries.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase),
            _ => entries.OrderByDescending(e => e.SizeBytes)
        };
    }
}

