using System.Collections.Concurrent;
using System.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace SimpleDisk.Infrastructure.Persistence;

/// <summary>
/// Thread-safe, idempotent SQLite schema initializer and self-healer that guarantees all Phase 1–8 tables
/// and columns exist even when upgrading from an earlier local database file.
/// </summary>
public static class SqliteDatabaseInitializer
{
    private static readonly SemaphoreSlim SyncLock = new(1, 1);
    private static readonly ConcurrentDictionary<string, bool> InitializedSources = new(StringComparer.OrdinalIgnoreCase);

    public static async Task EnsureInitializedAsync(
        IDbContextFactory<SimpleDiskDbContext> dbContextFactory,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dbContextFactory);

        await using var probeContext = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var connectionString = probeContext.Database.GetConnectionString() ?? "default";

        if (InitializedSources.ContainsKey(connectionString))
        {
            return;
        }

        await SyncLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (InitializedSources.ContainsKey(connectionString))
            {
                return;
            }

            await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

            try
            {
                await db.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                // If an older database has partial schema state that conflicts with EF migration history,
                // self-heal all tables and columns explicitly below.
            }

            await EnsureTablesAndColumnsAsync(db, cancellationToken).ConfigureAwait(false);
            InitializedSources[connectionString] = true;
        }
        finally
        {
            SyncLock.Release();
        }
    }

    private static async Task EnsureTablesAndColumnsAsync(
        SimpleDiskDbContext db,
        CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS AppSettings (
                Id INTEGER NOT NULL CONSTRAINT PK_AppSettings PRIMARY KEY,
                Theme TEXT NOT NULL DEFAULT 'Dark',
                IncludeNetworkDrives INTEGER NOT NULL DEFAULT 0,
                LargeFileThresholdMb INTEGER NOT NULL DEFAULT 500,
                DuplicateMinSizeKb INTEGER NOT NULL DEFAULT 100,
                AlwaysPreviewDryRunFirst INTEGER NOT NULL DEFAULT 1,
                AllowPermanentDelete INTEGER NOT NULL DEFAULT 0,
                AnonymizeExportedPaths INTEGER NOT NULL DEFAULT 1,
                ExcludedPathsDelimited TEXT NOT NULL DEFAULT '',
                DisabledRuleIdsDelimited TEXT NOT NULL DEFAULT '',
                HasSeenWelcomeScreen INTEGER NOT NULL DEFAULT 0,
                OptInUpdateCheckEnabled INTEGER NOT NULL DEFAULT 0,
                UpdateFeedUrl TEXT NOT NULL DEFAULT '',
                WindowLeft REAL NULL,
                WindowTop REAL NULL,
                WindowWidth REAL NOT NULL DEFAULT 1220.0,
                WindowHeight REAL NOT NULL DEFAULT 780.0,
                IsWindowMaximized INTEGER NOT NULL DEFAULT 0,
                UpdatedAtUtc TEXT NOT NULL
            );
            """,
            cancellationToken).ConfigureAwait(false);

        await EnsureAppSettingsColumnsAsync(db, cancellationToken).ConfigureAwait(false);

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS ScanRecords (
                Id TEXT NOT NULL CONSTRAINT PK_ScanRecords PRIMARY KEY,
                VolumeId TEXT NOT NULL,
                DriveLabel TEXT NOT NULL,
                RootPath TEXT NOT NULL,
                FileSystem TEXT NOT NULL,
                StartedAtUtc TEXT NOT NULL,
                DurationMs INTEGER NOT NULL,
                TotalFiles INTEGER NOT NULL,
                TotalFolders INTEGER NOT NULL,
                TotalBytes INTEGER NOT NULL,
                UsedBytesAtScan INTEGER NOT NULL,
                FreeBytesAtScan INTEGER NOT NULL,
                Status INTEGER NOT NULL,
                ErrorCount INTEGER NOT NULL
            );
            """,
            cancellationToken).ConfigureAwait(false);

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS QuarantineItems (
                Id TEXT NOT NULL CONSTRAINT PK_QuarantineItems PRIMARY KEY,
                OperationId TEXT NOT NULL,
                OriginalPath TEXT NOT NULL,
                QuarantinePath TEXT NOT NULL,
                SizeBytes INTEGER NOT NULL,
                VolumeId TEXT NOT NULL,
                DriveRootPath TEXT NOT NULL,
                CreatedAtUtc TEXT NOT NULL,
                RuleId TEXT NOT NULL,
                Reason TEXT NOT NULL,
                Status INTEGER NOT NULL
            );
            """,
            cancellationToken).ConfigureAwait(false);

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS CleanupOperations (
                Id TEXT NOT NULL CONSTRAINT PK_CleanupOperations PRIMARY KEY,
                ExecutedAtUtc TEXT NOT NULL,
                VolumeId TEXT NOT NULL,
                DriveLabel TEXT NOT NULL,
                RootPath TEXT NOT NULL,
                SucceededCount INTEGER NOT NULL,
                SkippedCount INTEGER NOT NULL,
                FailedCount INTEGER NOT NULL,
                BytesReclaimed INTEGER NOT NULL,
                PrimaryMode INTEGER NOT NULL,
                IsDryRun INTEGER NOT NULL
            );
            """,
            cancellationToken).ConfigureAwait(false);

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS ScanSnapshots (
                ScanId TEXT NOT NULL CONSTRAINT PK_ScanSnapshots PRIMARY KEY,
                VolumeId TEXT NOT NULL,
                CapturedAtUtc TEXT NOT NULL,
                TotalScannedBytes INTEGER NOT NULL,
                TopFoldersPayload TEXT NOT NULL,
                CategoryTotalsPayload TEXT NOT NULL
            );
            """,
            cancellationToken).ConfigureAwait(false);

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
    }

    private static async Task EnsureAppSettingsColumnsAsync(
        SimpleDiskDbContext db,
        CancellationToken cancellationToken)
    {
        var conn = (SqliteConnection)db.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open)
        {
            await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
        }

        var existingColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "PRAGMA table_info(AppSettings);";
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                existingColumns.Add(reader.GetString(1));
            }
        }

        var requiredColumns = new (string Name, string DefinitionSql)[]
        {
            ("DuplicateMinSizeKb", "INTEGER NOT NULL DEFAULT 100"),
            ("AlwaysPreviewDryRunFirst", "INTEGER NOT NULL DEFAULT 1"),
            ("AllowPermanentDelete", "INTEGER NOT NULL DEFAULT 0"),
            ("AnonymizeExportedPaths", "INTEGER NOT NULL DEFAULT 1"),
            ("ExcludedPathsDelimited", "TEXT NOT NULL DEFAULT ''"),
            ("DisabledRuleIdsDelimited", "TEXT NOT NULL DEFAULT ''"),
            ("HasSeenWelcomeScreen", "INTEGER NOT NULL DEFAULT 0"),
            ("OptInUpdateCheckEnabled", "INTEGER NOT NULL DEFAULT 0"),
            ("UpdateFeedUrl", "TEXT NOT NULL DEFAULT ''")
        };

        foreach (var (name, defSql) in requiredColumns)
        {
            if (!existingColumns.Contains(name))
            {
                await using var alterCmd = conn.CreateCommand();
                alterCmd.CommandText = $"ALTER TABLE AppSettings ADD COLUMN {name} {defSql};";
                await alterCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
