namespace SimpleDisk.Core.Entities;

/// <summary>
/// Persisted application settings and shell window placement state.
/// </summary>
public sealed class AppSettings
{
    public const string LockedThemeName = "Dark";
    public const int DefaultLargeFileThresholdMb = 500;
    public const int DefaultDuplicateMinSizeKb = 100;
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

    /// <summary>
    /// Minimum size in kilobytes for duplicate detection candidates (default 100 KB).
    /// </summary>
    public int DuplicateMinSizeKb { get; set; } = DefaultDuplicateMinSizeKb;

    /// <summary>
    /// Whether cleanup actions default to dry-run preview mode first (default true).
    /// </summary>
    public bool AlwaysPreviewDryRunFirst { get; set; } = true;

    /// <summary>
    /// Whether permanent deletion is enabled as an option (default false; still requires typed 'DELETE').
    /// </summary>
    public bool AllowPermanentDelete { get; set; }

    /// <summary>
    /// Whether exported HTML/CSV reports anonymize the user profile path as %USERPROFILE% (default true).
    /// </summary>
    public bool AnonymizeExportedPaths { get; set; } = true;

    /// <summary>
    /// Semicolon-separated list of user-excluded folder paths that recommendations and cleanup must never touch.
    /// </summary>
    public string ExcludedPathsDelimited { get; set; } = string.Empty;

    /// <summary>
    /// Semicolon-separated list of recommendation RuleIds disabled by the user.
    /// </summary>
    public string DisabledRuleIdsDelimited { get; set; } = string.Empty;

    /// <summary>
    /// Whether the user has dismissed the first-run welcome safety notice.
    /// </summary>
    public bool HasSeenWelcomeScreen { get; set; }

    /// <summary>
    /// Strictly opt-in manual update check toggle (default false; no network calls unless enabled and clicked).
    /// </summary>
    public bool OptInUpdateCheckEnabled { get; set; }

    /// <summary>
    /// Configurable release feed URL for opt-in update checks.
    /// </summary>
    public string UpdateFeedUrl { get; set; } = string.Empty;

    public double? WindowLeft { get; set; }

    public double? WindowTop { get; set; }

    public double WindowWidth { get; set; } = DefaultWindowWidth;

    public double WindowHeight { get; set; } = DefaultWindowHeight;

    public bool IsWindowMaximized { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    public IReadOnlyList<string> GetExcludedPaths()
    {
        if (string.IsNullOrWhiteSpace(ExcludedPathsDelimited))
        {
            return [];
        }

        return ExcludedPathsDelimited
            .Split([';', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public HashSet<string> GetDisabledRuleIds()
    {
        if (string.IsNullOrWhiteSpace(DisabledRuleIdsDelimited))
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        return DisabledRuleIdsDelimited
            .Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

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

        if (DuplicateMinSizeKb < 1)
        {
            DuplicateMinSizeKb = DefaultDuplicateMinSizeKb;
        }

        if (WindowWidth < 960)
        {
            WindowWidth = DefaultWindowWidth;
        }

        if (WindowHeight < 640)
        {
            WindowHeight = DefaultWindowHeight;
        }

        ExcludedPathsDelimited ??= string.Empty;
        DisabledRuleIdsDelimited ??= string.Empty;
        UpdateFeedUrl ??= string.Empty;
        UpdatedAtUtc = DateTimeOffset.UtcNow;
    }
}
