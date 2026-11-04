using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SimpleDisk.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AddScanRecords : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);

        migrationBuilder.CreateTable(
            name: "ScanRecords",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                VolumeId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                DriveLabel = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                RootPath = table.Column<string>(type: "TEXT", maxLength: 260, nullable: false),
                FileSystem = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                StartedAtUtc = table.Column<string>(type: "TEXT", nullable: false),
                DurationMs = table.Column<long>(type: "INTEGER", nullable: false),
                TotalFiles = table.Column<long>(type: "INTEGER", nullable: false),
                TotalFolders = table.Column<long>(type: "INTEGER", nullable: false),
                TotalBytes = table.Column<long>(type: "INTEGER", nullable: false),
                UsedBytesAtScan = table.Column<long>(type: "INTEGER", nullable: false),
                FreeBytesAtScan = table.Column<long>(type: "INTEGER", nullable: false),
                Status = table.Column<int>(type: "INTEGER", nullable: false),
                ErrorCount = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ScanRecords", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ScanRecords_StartedAtUtc",
            table: "ScanRecords",
            column: "StartedAtUtc");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);

        migrationBuilder.DropTable(
            name: "ScanRecords");
    }
}

