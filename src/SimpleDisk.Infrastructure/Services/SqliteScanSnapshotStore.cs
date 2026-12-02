using Microsoft.EntityFrameworkCore;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Core.Entities;
using SimpleDisk.Infrastructure.Persistence;

namespace SimpleDisk.Infrastructure.Services;

/// <summary>
/// Persists compact scan snapshots in SQLite via EF Core for historical comparison and trend analysis.
/// </summary>
public sealed class SqliteScanSnapshotStore : IScanSnapshotStore
{
    private readonly IDbContextFactory<SimpleDiskDbContext> _dbContextFactory;

    public SqliteScanSnapshotStore(IDbContextFactory<SimpleDiskDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory ?? throw new ArgumentNullException(nameof(dbContextFactory));
    }

    public async Task SaveSnapshotAsync(ScanSnapshotRecord snapshot, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        await EnsureMigratedAsync(cancellationToken).ConfigureAwait(false);

        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var existing = await db.ScanSnapshots
            .FirstOrDefaultAsync(x => x.ScanId == snapshot.ScanId, cancellationToken)
            .ConfigureAwait(false);

        if (existing is null)
        {
            db.ScanSnapshots.Add(snapshot);
        }
        else
        {
            existing.VolumeId = snapshot.VolumeId;
            existing.CapturedAtUtc = snapshot.CapturedAtUtc;
            existing.TotalScannedBytes = snapshot.TotalScannedBytes;
            existing.TopFoldersPayload = snapshot.TopFoldersPayload;
            existing.CategoryTotalsPayload = snapshot.CategoryTotalsPayload;
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<ScanSnapshotRecord?> GetSnapshotAsync(
        Guid scanId,
        CancellationToken cancellationToken = default)
    {
        await EnsureMigratedAsync(cancellationToken).ConfigureAwait(false);

        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await db.ScanSnapshots
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.ScanId == scanId, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ScanSnapshotRecord>> GetVolumeSnapshotsAsync(
        string volumeId,
        CancellationToken cancellationToken = default)
    {
        await EnsureMigratedAsync(cancellationToken).ConfigureAwait(false);

        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var query = db.ScanSnapshots.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(volumeId))
        {
            query = query.Where(x => x.VolumeId == volumeId);
        }

        var items = await query.ToListAsync(cancellationToken).ConfigureAwait(false);
        return items
            .OrderByDescending(x => x.CapturedAtUtc)
            .ToArray();
    }

    private Task EnsureMigratedAsync(CancellationToken cancellationToken)
    {
        return SqliteDatabaseInitializer.EnsureInitializedAsync(_dbContextFactory, cancellationToken);
    }
}
