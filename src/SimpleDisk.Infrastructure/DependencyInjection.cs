using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Infrastructure.Cleanup;
using SimpleDisk.Infrastructure.Drives;
using SimpleDisk.Infrastructure.Duplicates;
using SimpleDisk.Infrastructure.Persistence;
using SimpleDisk.Infrastructure.Scanning;
using SimpleDisk.Infrastructure.Services;

namespace SimpleDisk.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers Infrastructure persistence, drive detection, scanning, duplicate detection, and safe cleanup services.
    /// </summary>
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration? configuration = null,
        string? customDatabasePath = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var dbPath = string.IsNullOrWhiteSpace(customDatabasePath)
            ? configuration?["Persistence:DatabasePath"]
            : customDatabasePath;

        if (string.IsNullOrWhiteSpace(dbPath))
        {
            dbPath = AppDataPaths.GetDatabasePath();
        }
        else
        {
            var directory = Path.GetDirectoryName(dbPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }
        }

        var connectionString = $"Data Source={dbPath}";

        services.AddDbContextFactory<SimpleDiskDbContext>(options =>
            options.UseSqlite(connectionString));

        services.AddSingleton<ISettingsService, SqliteSettingsService>();
        services.AddSingleton<IScanHistoryStore, SqliteScanHistoryStore>();
        services.AddSingleton<IScanSnapshotStore, SqliteScanSnapshotStore>();
        services.AddSingleton<IHashCacheStore, SqliteHashCacheStore>();
        services.AddSingleton<IQuarantineStore, SqliteQuarantineStore>();
        services.AddSingleton<IFileSystem, RealFileSystem>();
        services.AddSingleton<IDuplicateDetector, DuplicateDetector>();
        services.AddSingleton<IDriveService, WindowsDriveService>();
        services.AddSingleton<IScanService>(sp => new FileSystemScanner(
            sp.GetRequiredService<IScanHistoryStore>(),
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<FileSystemScanner>>()));

        return services;
    }
}
