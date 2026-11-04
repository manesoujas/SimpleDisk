using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Core.Entities;
using SimpleDisk.Infrastructure.Persistence;

namespace SimpleDisk.Infrastructure.Services;

/// <summary>
/// Persists application settings in SQLite via EF Core.
/// </summary>
public sealed class SqliteSettingsService : ISettingsService, IDisposable
{
    private readonly IDbContextFactory<SimpleDiskDbContext> _dbContextFactory;
    private readonly ILogger<SqliteSettingsService> _logger;
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private bool _isInitialized;

    public SqliteSettingsService(
        IDbContextFactory<SimpleDiskDbContext> dbContextFactory,
        ILogger<SqliteSettingsService> logger)
    {
        _dbContextFactory = dbContextFactory ?? throw new ArgumentNullException(nameof(dbContextFactory));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<AppSettings> GetSettingsAsync(CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var settings = await dbContext.Settings
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == 1, cancellationToken)
            .ConfigureAwait(false);

        if (settings is not null)
        {
            settings.Normalize();
            return settings;
        }

        var defaults = new AppSettings { Id = 1 };
        defaults.Normalize();

        dbContext.Settings.Add(defaults);
        await dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        _logger.LogInformation("Initialized default application settings in SQLite database.");

        return defaults;
    }

    public async Task SaveSettingsAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);

        settings.Id = 1;
        settings.Normalize();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var existing = await dbContext.Settings
            .FirstOrDefaultAsync(x => x.Id == 1, cancellationToken)
            .ConfigureAwait(false);

        if (existing is null)
        {
            dbContext.Settings.Add(settings);
        }
        else
        {
            existing.Theme = settings.Theme;
            existing.IncludeNetworkDrives = settings.IncludeNetworkDrives;
            existing.LargeFileThresholdMb = settings.LargeFileThresholdMb;
            existing.DuplicateMinSizeKb = settings.DuplicateMinSizeKb;
            existing.AlwaysPreviewDryRunFirst = settings.AlwaysPreviewDryRunFirst;
            existing.AllowPermanentDelete = settings.AllowPermanentDelete;
            existing.AnonymizeExportedPaths = settings.AnonymizeExportedPaths;
            existing.ExcludedPathsDelimited = settings.ExcludedPathsDelimited;
            existing.DisabledRuleIdsDelimited = settings.DisabledRuleIdsDelimited;
            existing.HasSeenWelcomeScreen = settings.HasSeenWelcomeScreen;
            existing.OptInUpdateCheckEnabled = settings.OptInUpdateCheckEnabled;
            existing.UpdateFeedUrl = settings.UpdateFeedUrl;
            existing.WindowLeft = settings.WindowLeft;
            existing.WindowTop = settings.WindowTop;
            existing.WindowWidth = settings.WindowWidth;
            existing.WindowHeight = settings.WindowHeight;
            existing.IsWindowMaximized = settings.IsWindowMaximized;
            existing.UpdatedAtUtc = settings.UpdatedAtUtc;
        }

        await dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        _logger.LogInformation(
            "Saved application settings (IncludeNetworkDrives={IncludeNetworkDrives}, LargeFileThresholdMb={LargeFileThresholdMb}, DuplicateMinSizeKb={DuplicateMinSizeKb}).",
            settings.IncludeNetworkDrives,
            settings.LargeFileThresholdMb,
            settings.DuplicateMinSizeKb);
    }

    private async Task EnsureInitializedAsync(CancellationToken cancellationToken)
    {
        if (_isInitialized)
        {
            return;
        }

        await _initLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_isInitialized)
            {
                return;
            }

            await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            await dbContext.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
            _isInitialized = true;
        }
        finally
        {
            _initLock.Release();
        }
    }

    public void Dispose()
    {
        _initLock.Dispose();
    }
}
