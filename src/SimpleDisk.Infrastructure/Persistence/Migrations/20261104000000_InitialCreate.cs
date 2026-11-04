using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SimpleDisk.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);

        migrationBuilder.CreateTable(
            name: "AppSettings",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false),
                Theme = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false, defaultValue: "Dark"),
                IncludeNetworkDrives = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                LargeFileThresholdMb = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 500),
                WindowLeft = table.Column<double>(type: "REAL", nullable: true),
                WindowTop = table.Column<double>(type: "REAL", nullable: true),
                WindowWidth = table.Column<double>(type: "REAL", nullable: false, defaultValue: 1220.0),
                WindowHeight = table.Column<double>(type: "REAL", nullable: false, defaultValue: 780.0),
                IsWindowMaximized = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                UpdatedAtUtc = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AppSettings", x => x.Id);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);

        migrationBuilder.DropTable(
            name: "AppSettings");
    }
}

