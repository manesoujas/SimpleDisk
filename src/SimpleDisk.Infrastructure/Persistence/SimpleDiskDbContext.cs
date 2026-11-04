using Microsoft.EntityFrameworkCore;
using SimpleDisk.Core.Entities;

namespace SimpleDisk.Infrastructure.Persistence;

/// <summary>
/// EF Core database context for SimpleDisk local persistence (settings, scan history, summaries, quarantine).
/// </summary>
public sealed class SimpleDiskDbContext : DbContext
{
    public SimpleDiskDbContext(DbContextOptions<SimpleDiskDbContext> options)
        : base(options)
    {
    }

    public DbSet<AppSettings> Settings => Set<AppSettings>();

    public DbSet<ScanRecord> ScanRecords => Set<ScanRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<AppSettings>(entity =>
        {
            entity.ToTable("AppSettings");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Theme)
                .IsRequired()
                .HasMaxLength(32)
                .HasDefaultValue(AppSettings.LockedThemeName);
            entity.Property(x => x.IncludeNetworkDrives)
                .IsRequired()
                .HasDefaultValue(false);
            entity.Property(x => x.LargeFileThresholdMb)
                .IsRequired()
                .HasDefaultValue(AppSettings.DefaultLargeFileThresholdMb);
            entity.Property(x => x.WindowWidth)
                .IsRequired()
                .HasDefaultValue(AppSettings.DefaultWindowWidth);
            entity.Property(x => x.WindowHeight)
                .IsRequired()
                .HasDefaultValue(AppSettings.DefaultWindowHeight);
            entity.Property(x => x.IsWindowMaximized)
                .IsRequired()
                .HasDefaultValue(false);
            entity.Property(x => x.UpdatedAtUtc)
                .IsRequired();
            entity.Ignore(x => x.LargeFileThresholdBytes);
        });

        modelBuilder.Entity<ScanRecord>(entity =>
        {
            entity.ToTable("ScanRecords");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.VolumeId)
                .IsRequired()
                .HasMaxLength(64);
            entity.Property(x => x.DriveLabel)
                .IsRequired()
                .HasMaxLength(128);
            entity.Property(x => x.RootPath)
                .IsRequired()
                .HasMaxLength(260);
            entity.Property(x => x.FileSystem)
                .IsRequired()
                .HasMaxLength(32);
            entity.Property(x => x.StartedAtUtc)
                .IsRequired();
            entity.Property(x => x.DurationMs)
                .IsRequired();
            entity.Property(x => x.TotalFiles)
                .IsRequired();
            entity.Property(x => x.TotalFolders)
                .IsRequired();
            entity.Property(x => x.TotalBytes)
                .IsRequired();
            entity.Property(x => x.UsedBytesAtScan)
                .IsRequired();
            entity.Property(x => x.FreeBytesAtScan)
                .IsRequired();
            entity.Property(x => x.Status)
                .IsRequired();
            entity.Property(x => x.ErrorCount)
                .IsRequired();
            entity.HasIndex(x => x.StartedAtUtc);
        });
    }
}
