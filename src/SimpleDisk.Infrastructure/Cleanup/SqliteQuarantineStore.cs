using Microsoft.EntityFrameworkCore;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Core.Cleanup;
using SimpleDisk.Core.Entities;
using SimpleDisk.Infrastructure.Persistence;

namespace SimpleDisk.Infrastructure.Cleanup;

/// <summary>
/// Persists quarantine items and cleanup operation history in SQLite via EF Core.
/// </summary>
public sealed class SqliteQuarantineStore : IQuarantineStore, IDisposable
{
    private readonly IDbContextFactory<SimpleDiskDbContext> _dbContextFactory;
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private bool _initialized;

    public SqliteQuarantineStore(IDbContextFactory<SimpleDiskDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory ?? throw new ArgumentNullException(nameof(dbContextFactory));
    }

    public async Task AddQuarantineItemAsync(QuarantineItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        await EnsureMigratedAsync(cancellationToken).ConfigureAwait(false);

        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        db.QuarantineItems.Add(item);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task UpdateQuarantineItemStatusAsync(
        Guid id,
        QuarantineItemStatus status,
        CancellationToken cancellationToken = default)
    {
        await EnsureMigratedAsync(cancellationToken).ConfigureAwait(false);

        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var existing = await db.QuarantineItems
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            .ConfigureAwait(false);

        if (existing is null)
        {
            return;
        }

        existing.Status = status;
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<QuarantineItem?> GetQuarantineItemAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        await EnsureMigratedAsync(cancellationToken).ConfigureAwait(false);

        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await db.QuarantineItems
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<QuarantineItem>> GetActiveQuarantineItemsAsync(
        CancellationToken cancellationToken = default)
    {
        await EnsureMigratedAsync(cancellationToken).ConfigureAwait(false);

        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var items = await db.QuarantineItems
            .AsNoTracking()
            .Where(x => x.Status == QuarantineItemStatus.Quarantined)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return items
            .OrderByDescending(x => x.CreatedAtUtc)
            .ToArray();
    }

    public async Task AddCleanupOperationAsync(
        CleanupOperationRecord record,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);
        await EnsureMigratedAsync(cancellationToken).ConfigureAwait(false);

        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        db.CleanupOperations.Add(record);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<CleanupOperationRecord>> GetRecentOperationsAsync(
        int maxCount = 50,
        CancellationToken cancellationToken = default)
    {
        await EnsureMigratedAsync(cancellationToken).ConfigureAwait(false);

        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var items = await db.CleanupOperations
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return items
            .OrderByDescending(x => x.ExecutedAtUtc)
            .Take(Math.Max(1, maxCount))
            .ToArray();
    }

    public async Task ClearAllHistoryAndSettingsAsync(CancellationToken cancellationToken = default)
    {
        await EnsureMigratedAsync(cancellationToken).ConfigureAwait(false);

        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM ScanSnapshots;", cancellationToken).ConfigureAwait(false);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM ScanRecords;", cancellationToken).ConfigureAwait(false);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM CleanupOperations;", cancellationToken).ConfigureAwait(false);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM QuarantineItems;", cancellationToken).ConfigureAwait(false);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM FileHashCache;", cancellationToken).ConfigureAwait(false);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM AppSettings;", cancellationToken).ConfigureAwait(false);
    }

    private async Task EnsureMigratedAsync(CancellationToken cancellationToken)
    {
        if (_initialized)
        {
            return;
        }

        await _initLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_initialized)
            {
                return;
            }

            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            await db.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
            _initialized = true;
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
