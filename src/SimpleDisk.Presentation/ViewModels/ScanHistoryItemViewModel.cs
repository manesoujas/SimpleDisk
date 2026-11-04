using SimpleDisk.Core.Entities;
using SimpleDisk.Core.Enums;
using SimpleDisk.Core.Formatting;

namespace SimpleDisk.Presentation.ViewModels;

/// <summary>
/// Presentation item for a persisted <see cref="ScanRecord"/> in Scan History.
/// </summary>
public sealed class ScanHistoryItemViewModel
{
    public ScanHistoryItemViewModel(ScanRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        Id = record.Id;
        DriveDisplay = string.IsNullOrWhiteSpace(record.DriveLabel)
            ? record.RootPath
            : $"{record.DriveLabel} ({record.RootPath})";
        VolumeId = record.VolumeId;
        FileSystem = record.FileSystem;
        StartedLocalText = record.StartedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
        StatusText = record.Status switch
        {
            ScanSessionStatus.DriveDisconnected => "Drive Disconnected (Partial)",
            ScanSessionStatus.Cancelled => "Cancelled (Partial)",
            _ => record.Status.ToString()
        };
        StatsText = $"{record.TotalFiles:N0} files • {record.TotalFolders:N0} folders • {ByteSizeFormatter.Format(record.TotalBytes)}";
        DurationText = record.DurationMs < 1000
            ? $"{record.DurationMs} ms"
            : $"{record.DurationMs / 1000.0:F1} s";
        ErrorCountText = record.ErrorCount == 0
            ? "No errors"
            : $"{record.ErrorCount:N0} skipped/errors";
    }

    public Guid Id { get; }

    public string DriveDisplay { get; }

    public string VolumeId { get; }

    public string FileSystem { get; }

    public string StartedLocalText { get; }

    public string StatusText { get; }

    public string StatsText { get; }

    public string DurationText { get; }

    public string ErrorCountText { get; }
}

