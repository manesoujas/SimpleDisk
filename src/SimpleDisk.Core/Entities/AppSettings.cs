namespace SimpleDisk.Core.Entities;

/// <summary>
/// Persisted application settings and shell window placement state.
/// </summary>
public sealed class AppSettings
{
    public const string LockedThemeName = "Dark";
    public const int DefaultLargeFileThresholdMb = 500;
    public const double DefaultWindowWidth = 1220;
    public const double DefaultWindowHeight = 780;

    public int Id { get; set; } = 1;

    /// <summary>
    /// Application theme. Locked to Dark in v1.
    /// </summary>
    public string Theme { get; set; } = LockedThemeName;

    /// <summary>
    /// Whether network drives should be included in drive detection and scanning.
    /// </summary>
    public bool IncludeNetworkDrives { get; set; }

    /// <summary>
    /// Minimum size in megabytes for a file to be classified as a large file.
    /// </summary>
    public int LargeFileThresholdMb { get; set; } = DefaultLargeFileThresholdMb;

    /// <summary>
    /// Computed threshold in bytes based on <see cref="LargeFileThresholdMb"/>.
    /// </summary>
    public long LargeFileThresholdBytes => (long)LargeFileThresholdMb * 1024L * 1024L;

    public double? WindowLeft { get; set; }

    public double? WindowTop { get; set; }

    public double WindowWidth { get; set; } = DefaultWindowWidth;

    public double WindowHeight { get; set; } = DefaultWindowHeight;

    public bool IsWindowMaximized { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// Enforces domain invariants on settings before persistence.
    /// </summary>
    public void Normalize()
    {
        Theme = LockedThemeName;

        if (LargeFileThresholdMb < 1)
        {
            LargeFileThresholdMb = DefaultLargeFileThresholdMb;
        }

        if (WindowWidth < 960)
        {
            WindowWidth = DefaultWindowWidth;
        }

        if (WindowHeight < 640)
        {
            WindowHeight = DefaultWindowHeight;
        }

        UpdatedAtUtc = DateTimeOffset.UtcNow;
    }
}

