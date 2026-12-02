using SimpleDisk.Core.Enums;

namespace SimpleDisk.Core.Models;

/// <summary>
/// Describes a detected storage volume and its filesystem capabilities.
/// </summary>
public sealed record DriveDescriptor
{
    public required string VolumeId { get; init; }

    public required string Label { get; init; }

    public required string RootPath { get; init; }

    public required string FileSystem { get; init; }

    public required long TotalBytes { get; init; }

    public required long FreeBytes { get; init; }

    public required DriveKind Kind { get; init; }

    public StorageBusKind BusKind { get; init; } = StorageBusKind.Unknown;

    public string? LegacySerialVolumeId { get; init; }

    public required bool IsWritable { get; init; }

    public required bool IsReadOnly { get; init; }

    public required bool IsLocked { get; init; }

    public required bool HasRecycleBin { get; init; }

    public required bool SupportsHardLinks { get; init; }

    public long UsedBytes => Math.Max(0L, TotalBytes - FreeBytes);

    public double UsagePercentage => TotalBytes > 0
        ? Math.Clamp((double)UsedBytes / TotalBytes * 100.0, 0.0, 100.0)
        : 0.0;

    /// <summary>
    /// True when the drive cannot be modified (read-only media or BitLocker locked) and only analysis is permitted.
    /// </summary>
    public bool IsAnalyzeOnly => !IsWritable || IsReadOnly || IsLocked;

    public string DriveLetter => RootPath.TrimEnd('\\', '/');

    public string DisplayName => string.IsNullOrWhiteSpace(Label)
        ? $"{Kind} Volume ({DriveLetter})"
        : $"{Label} ({DriveLetter})";
}

