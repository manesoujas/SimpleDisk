using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SimpleDisk.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AddPhase4To7Tables : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);

        migrationBuilder.AddColumn<int>(
            name: "DuplicateMinSizeKb",
            table: "AppSettings",
            type: "INTEGER",
            nullable: false,
            defaultValue: 100);

        migrationBuilder.AddColumn<bool>(
            name: "AlwaysPreviewDryRunFirst",
            table: "AppSettings",
            type: "INTEGER",
            nullable: false,
            defaultValue: true);

        migrationBuilder.AddColumn<bool>(
            name: "AllowPermanentDelete",
            table: "AppSettings",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "AnonymizeExportedPaths",
            table: "AppSettings",
            type: "INTEGER",
            nullable: false,
            defaultValue: true);

        migrationBuilder.AddColumn<string>(
            name: "ExcludedPathsDelimited",
            table: "AppSettings",
            type: "TEXT",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "DisabledRuleIdsDelimited",
            table: "AppSettings",
            type: "TEXT",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<bool>(
            name: "HasSeenWelcomeScreen",
            table: "AppSettings",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "OptInUpdateCheckEnabled",
            table: "AppSettings",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "UpdateFeedUrl",
            table: "AppSettings",
            type: "TEXT",
            nullable: false,
            defaultValue: "");

        migrationBuilder.CreateTable(
            name: "QuarantineItems",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                OperationId = table.Column<Guid>(type: "TEXT", nullable: false),
                OriginalPath = table.Column<string>(type: "TEXT", nullable: false),
                QuarantinePath = table.Column<string>(type: "TEXT", nullable: false),
                SizeBytes = table.Column<long>(type: "INTEGER", nullable: false),
                VolumeId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                DriveRootPath = table.Column<string>(type: "TEXT", maxLength: 260, nullable: false),
                CreatedAtUtc = table.Column<string>(type: "TEXT", nullable: false),
                RuleId = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                Reason = table.Column<string>(type: "TEXT", nullable: false),
                Status = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_QuarantineItems", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_QuarantineItems_CreatedAtUtc",
            table: "QuarantineItems",
            column: "CreatedAtUtc");

        migrationBuilder.CreateTable(
            name: "CleanupOperations",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                ExecutedAtUtc = table.Column<string>(type: "TEXT", nullable: false),
                VolumeId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                DriveLabel = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                RootPath = table.Column<string>(type: "TEXT", maxLength: 260, nullable: false),
                SucceededCount = table.Column<int>(type: "INTEGER", nullable: false),
                SkippedCount = table.Column<int>(type: "INTEGER", nullable: false),
                FailedCount = table.Column<int>(type: "INTEGER", nullable: false),
                BytesReclaimed = table.Column<long>(type: "INTEGER", nullable: false),
                PrimaryMode = table.Column<int>(type: "INTEGER", nullable: false),
                IsDryRun = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CleanupOperations", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CleanupOperations_ExecutedAtUtc",
            table: "CleanupOperations",
            column: "ExecutedAtUtc");

        migrationBuilder.CreateTable(
            name: "ScanSnapshots",
            columns: table => new
            {
                ScanId = table.Column<Guid>(type: "TEXT", nullable: false),
                VolumeId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                CapturedAtUtc = table.Column<string>(type: "TEXT", nullable: false),
                TotalScannedBytes = table.Column<long>(type: "INTEGER", nullable: false),
                TopFoldersPayload = table.Column<string>(type: "TEXT", nullable: false),
                CategoryTotalsPayload = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ScanSnapshots", x => x.ScanId);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ScanSnapshots_CapturedAtUtc",
            table: "ScanSnapshots",
            column: "CapturedAtUtc");

        migrationBuilder.Sql(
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
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);

        migrationBuilder.Sql("DROP TABLE IF EXISTS FileHashCache;");
        migrationBuilder.DropTable(name: "ScanSnapshots");
        migrationBuilder.DropTable(name: "CleanupOperations");
        migrationBuilder.DropTable(name: "QuarantineItems");
    }
}
