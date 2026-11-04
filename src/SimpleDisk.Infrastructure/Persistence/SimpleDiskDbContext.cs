using Microsoft.EntityFrameworkCore;
using SimpleDisk.Core.Entities;

namespace SimpleDisk.Infrastructure.Persistence;

/// <summary>
/// EF Core database context for SimpleDisk local persistence (settings, scan history, summaries, quarantine, snapshots).
/// </summary>
public sealed class SimpleDiskDbContext : DbContext
{
    public SimpleDiskDbContext(DbContextOptions<SimpleDiskDbContext> options)
        : base(options)
    {
    }

    public DbSet<AppSettings> Settings => Set<AppSettings>();

    public DbSet<ScanRecord> ScanRecords => Set<ScanRecord>();

    public DbSet<QuarantineItem> QuarantineItems => Set<QuarantineItem>();

    public DbSet<CleanupOperationRecord> CleanupOperations => Set<CleanupOperationRecord>();

    public DbSet<ScanSnapshotRecord> ScanSnapshots => Set<ScanSnapshotRecord>();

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
            entity.Property(x => x.DuplicateMinSizeKb)
                .IsRequired()
                .HasDefaultValue(AppSettings.DefaultDuplicateMinSizeKb);
            entity.Property(x => x.AlwaysPreviewDryRunFirst)
                .IsRequired()
                .HasDefaultValue(true);
            entity.Property(x => x.AllowPermanentDelete)
                .IsRequired()
                .HasDefaultValue(false);
            entity.Property(x => x.AnonymizeExportedPaths)
                .IsRequired()
                .HasDefaultValue(true);
            entity.Property(x => x.ExcludedPathsDelimited)
                .IsRequired()
                .HasDefaultValue(string.Empty);
            entity.Property(x => x.DisabledRuleIdsDelimited)
                .IsRequired()
                .HasDefaultValue(string.Empty);
            entity.Property(x => x.HasSeenWelcomeScreen)
                .IsRequired()
                .HasDefaultValue(false);
            entity.Property(x => x.OptInUpdateCheckEnabled)
                .IsRequired()
                .HasDefaultValue(false);
            entity.Property(x => x.UpdateFeedUrl)
                .IsRequired()
                .HasDefaultValue(string.Empty);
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

        modelBuilder.Entity<QuarantineItem>(entity =>
        {
            entity.ToTable("QuarantineItems");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.OperationId).IsRequired();
            entity.Property(x => x.OriginalPath).IsRequired();
            entity.Property(x => x.QuarantinePath).IsRequired();
            entity.Property(x => x.SizeBytes).IsRequired();
            entity.Property(x => x.VolumeId).IsRequired().HasMaxLength(64);
            entity.Property(x => x.DriveRootPath).IsRequired().HasMaxLength(260);
            entity.Property(x => x.CreatedAtUtc).IsRequired();
            entity.Property(x => x.RuleId).IsRequired().HasMaxLength(128);
            entity.Property(x => x.Reason).IsRequired();
            entity.Property(x => x.Status).IsRequired();
            entity.HasIndex(x => x.CreatedAtUtc);
        });

        modelBuilder.Entity<CleanupOperationRecord>(entity =>
        {
            entity.ToTable("CleanupOperations");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.ExecutedAtUtc).IsRequired();
            entity.Property(x => x.VolumeId).IsRequired().HasMaxLength(64);
            entity.Property(x => x.DriveLabel).IsRequired().HasMaxLength(128);
            entity.Property(x => x.RootPath).IsRequired().HasMaxLength(260);
            entity.Property(x => x.SucceededCount).IsRequired();
            entity.Property(x => x.SkippedCount).IsRequired();
            entity.Property(x => x.FailedCount).IsRequired();
            entity.Property(x => x.BytesReclaimed).IsRequired();
            entity.Property(x => x.PrimaryMode).IsRequired();
            entity.Property(x => x.IsDryRun).IsRequired();
            entity.HasIndex(x => x.ExecutedAtUtc);
        });

        modelBuilder.Entity<ScanSnapshotRecord>(entity =>
        {
            entity.ToTable("ScanSnapshots");
            entity.HasKey(x => x.ScanId);
            entity.Property(x => x.ScanId).ValueGeneratedNever();
            entity.Property(x => x.VolumeId).IsRequired().HasMaxLength(64);
            entity.Property(x => x.CapturedAtUtc).IsRequired();
            entity.Property(x => x.TotalScannedBytes).IsRequired();
            entity.Property(x => x.TopFoldersPayload).IsRequired();
            entity.Property(x => x.CategoryTotalsPayload).IsRequired();
            entity.HasIndex(x => x.CapturedAtUtc);
        });
    }
}
