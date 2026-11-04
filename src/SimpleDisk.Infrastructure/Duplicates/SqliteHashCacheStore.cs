using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Infrastructure.Persistence;

namespace SimpleDisk.Infrastructure.Duplicates;

/// <summary>
/// Persists full SHA-256 file hashes keyed by <c>(VolumeId, RelativePath, SizeBytes, LastModifiedTicks)</c> in SQLite.
/// </summary>
public sealed class SqliteHashCacheStore : IHashCacheStore, IDisposable
{
    private readonly IDbContextFactory<SimpleDiskDbContext> _dbContextFactory;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private bool _tableEnsured;

    public SqliteHashCacheStore(IDbContextFactory<SimpleDiskDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory ?? throw new ArgumentNullException(nameof(dbContextFactory));
    }

    public async Task<IReadOnlyDictionary<string, CachedFileHashEntry>> GetVolumeCacheAsync(
        string volumeId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(volumeId))
        {
            return new Dictionary<string, CachedFileHashEntry>(StringComparer.OrdinalIgnoreCase);
        }

        await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var conn = (SqliteConnection)db.Database.GetDbConnection();
        if (conn.State != System.Data.ConnectionState.Open)
        {
            await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
        }

        await using var cmd = conn.CreateCommand();
        cmd.CommandText =
            """
            SELECT RelativePath, SizeBytes, LastModifiedTicks, HashHex
            FROM FileHashCache
            WHERE VolumeId = $volumeId;
            """;
        cmd.Parameters.AddWithValue("$volumeId", volumeId);

        var dict = new Dictionary<string, CachedFileHashEntry>(StringComparer.OrdinalIgnoreCase);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var relPath = reader.GetString(0);
            var sizeBytes = reader.GetInt64(1);
            var ticks = reader.GetInt64(2);
            var hash = reader.GetString(3);
            dict[relPath] = new CachedFileHashEntry(relPath, sizeBytes, ticks, hash);
        }

        return dict;
    }

    public async Task UpsertVolumeHashesAsync(
        string volumeId,
        IReadOnlyList<CachedFileHashEntry> entries,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (string.IsNullOrWhiteSpace(volumeId) || entries.Count == 0)
        {
            return;
        }

        await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            var conn = (SqliteConnection)db.Database.GetDbConnection();
            if (conn.State != System.Data.ConnectionState.Open)
            {
                await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
            }

            await using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = (SqliteTransaction)tx;
            cmd.CommandText =
                """
                INSERT INTO FileHashCache (VolumeId, RelativePath, SizeBytes, LastModifiedTicks, HashHex, UpdatedAtUtc)
                VALUES ($volumeId, $relativePath, $sizeBytes, $lastModifiedTicks, $hashHex, $updatedAtUtc)
                ON CONFLICT (VolumeId, RelativePath) DO UPDATE SET
                    SizeBytes = excluded.SizeBytes,
                    LastModifiedTicks = excluded.LastModifiedTicks,
                    HashHex = excluded.HashHex,
                    UpdatedAtUtc = excluded.UpdatedAtUtc;
                """;

            var pVolume = cmd.Parameters.Add("$volumeId", SqliteType.Text);
            var pPath = cmd.Parameters.Add("$relativePath", SqliteType.Text);
            var pSize = cmd.Parameters.Add("$sizeBytes", SqliteType.Integer);
            var pTicks = cmd.Parameters.Add("$lastModifiedTicks", SqliteType.Integer);
            var pHash = cmd.Parameters.Add("$hashHex", SqliteType.Text);
            var pNow = cmd.Parameters.Add("$updatedAtUtc", SqliteType.Text);
            var nowStr = DateTimeOffset.UtcNow.ToString("O");

            pVolume.Value = volumeId;
            pNow.Value = nowStr;

            foreach (var entry in entries)
            {
                pPath.Value = entry.RelativePath;
                pSize.Value = entry.SizeBytes;
                pTicks.Value = entry.LastModifiedTicks;
                pHash.Value = entry.HashHex;
                await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task PurgeCacheAsync(CancellationToken cancellationToken = default)
    {
        await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            await db.Database.ExecuteSqlRawAsync("DELETE FROM FileHashCache;", cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task EnsureTableAsync(CancellationToken cancellationToken)
    {
        if (_tableEnsured)
        {
            return;
        }

        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_tableEnsured)
            {
                return;
            }

            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            await db.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
            await db.Database.ExecuteSqlRawAsync(
                """
                CREATE TABLE IF NOT EXISTS FileHashCache (
                    VolumeId TEXT NOT NULL,
                    RelativePath TEXT NOT NULL,
                    SizeBytes INTEGER NOT NULL,
                    LastModifiedTicks INTEGER NOT NULL,
                    HashHex TEXT NOT NULL,
                    UpdatedAtUtc TEXT NOT NULL,
                    PRIMARY KEY (VolumeId, RelativePath)
                );
                """,
                cancellationToken).ConfigureAwait(false);

            _tableEnsured = true;
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public void Dispose()
    {
        _writeLock.Dispose();
    }
}
