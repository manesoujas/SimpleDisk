using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace SimpleDisk.Infrastructure.Persistence;

/// <summary>
/// Design-time factory for generating EF Core SQLite migrations.
/// </summary>
public sealed class SimpleDiskDbContextFactory : IDesignTimeDbContextFactory<SimpleDiskDbContext>
{
    public SimpleDiskDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<SimpleDiskDbContext>();
        optionsBuilder.UseSqlite($"Data Source={AppDataPaths.GetDatabasePath()}");
        return new SimpleDiskDbContext(optionsBuilder.Options);
    }
}

