using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Core.Entities;
using SimpleDisk.Infrastructure.Persistence;

namespace SimpleDisk.Infrastructure.Services;

/// <summary>
/// SQLite-backed store for scan summary records (<see cref="ScanRecord"/>).
/// </summary>
public sealed class SqliteScanHistoryStore : IScanHistoryStore, IDisposable
{
    private readonly IDbContextFactory<SimpleDiskDbContext> _dbContextFactory;
    private readonly ILogger<SqliteScanHistoryStore> _logger;
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private bool _isInitialized;

    public SqliteScanHistoryStore(
        IDbContextFactory<SimpleDiskDbContext> dbContextFactory,
        ILogger<SqliteScanHistoryStore> logger)
    {
        _dbContextFactory = dbContextFactory ?? throw new ArgumentNullException(nameof(dbContextFactory));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task AddScanRecordAsync(ScanRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        dbContext.ScanRecords.Add(record);
        await dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        _logger.LogInformation(
            "Persisted scan summary {ScanId} for volume {VolumeId} (Status={Status}, Files={TotalFiles}).",
            record.Id,
            record.VolumeId,
            record.Status,
            record.TotalFiles);
    }

    public async Task<IReadOnlyList<ScanRecord>> GetRecentScansAsync(
        int maxCount = 50,
        CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var records = await dbContext.ScanRecords
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return records
            .OrderByDescending(x => x.StartedAtUtc)
            .Take(Math.Max(1, maxCount))
            .ToList();
    }

    public async Task<ScanRecord?> GetLatestScanAsync(CancellationToken cancellationToken = default)
    {
        var recent = await GetRecentScansAsync(1, cancellationToken).ConfigureAwait(false);
        return recent.Count > 0 ? recent[0] : null;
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

