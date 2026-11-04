using SimpleDisk.Core.Formatting;
using SimpleDisk.Core.Models;

namespace SimpleDisk.Presentation.ViewModels;

/// <summary>
/// Presentation wrapper for a detected <see cref="DriveDescriptor"/> card on the Dashboard.
/// </summary>
public sealed class DriveCardViewModel
{
    public DriveCardViewModel(DriveDescriptor drive)
    {
        Drive = drive ?? throw new ArgumentNullException(nameof(drive));
    }

    public DriveDescriptor Drive { get; }

    public string DisplayLabel => string.IsNullOrWhiteSpace(Drive.Label)
        ? $"{Drive.Kind} Drive"
        : Drive.Label;

    public string DriveLetter => Drive.DriveLetter;

    public string KindBadge => Drive.Kind.ToString();

    public string FileSystemBadge => Drive.FileSystem;

    public string VolumeId => Drive.VolumeId;

    public double UsagePercentage => Drive.UsagePercentage;

    public string UsageSummary => Drive.IsLocked
        ? "Volume is locked (BitLocker / Unmounted)"
        : $"{ByteSizeFormatter.Format(Drive.UsedBytes)} used of {ByteSizeFormatter.Format(Drive.TotalBytes)}";

    public string FreeSpaceSummary => Drive.IsLocked
        ? "Unlock volume in Windows Explorer to scan files"
        : $"{ByteSizeFormatter.Format(Drive.FreeBytes)} free ({Math.Max(0.0, 100.0 - Drive.UsagePercentage):F1}%)";

    public bool IsAnalyzeOnly => Drive.IsAnalyzeOnly;

    public string AnalyzeOnlyBadgeText => Drive.IsLocked
        ? "Locked • Analyze only"
        : "Analyze only";

    public bool CanScan => !Drive.IsLocked;
}

