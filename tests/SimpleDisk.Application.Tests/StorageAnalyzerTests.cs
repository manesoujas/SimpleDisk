using FluentAssertions;
using SimpleDisk.Application.Services;
using SimpleDisk.Core.Enums;
using SimpleDisk.Core.Indexing;
using SimpleDisk.Core.Models;

namespace SimpleDisk.Application.Tests;

public sealed class StorageAnalyzerTests
{
    [Fact]
    public async Task AnalyzeAsync_CategoryTotalsShouldSumToTotalScannedBytes_AndComputeTopFoldersAndAgeBuckets()
    {
        var now = new DateTimeOffset(2026, 11, 5, 0, 0, 0, TimeSpan.Zero);
        var extTable = new ExtensionTable();
        var root = new FolderNode("C:", @"C:\");

        var videosFolder = new FolderNode("Videos", @"C:\Videos", root);
        var docsFolder = new FolderNode("Documents", @"C:\Documents", root);
        var codeFolder = new FolderNode("Source", @"C:\Source", root);

        root.AddSubfolder(videosFolder);
        root.AddSubfolder(docsFolder);
        root.AddSubfolder(codeFolder);

        // 1. Recent video (10 days old, 600 MB)
        videosFolder.AddFile(new FileRecord(
            Name: "capture.mp4",
            SizeBytes: 600L * 1024 * 1024,
            LastModifiedTicks: now.AddDays(-10).UtcTicks,
            LastAccessedTicks: now.AddDays(-5).UtcTicks,
            Attributes: FileAttributes.Normal,
            ExtensionId: extTable.GetOrAddId("capture.mp4")));

        // 2. 60-day old document (50 MB)
        docsFolder.AddFile(new FileRecord(
            Name: "manual.pdf",
            SizeBytes: 50L * 1024 * 1024,
            LastModifiedTicks: now.AddDays(-60).UtcTicks,
            LastAccessedTicks: now.AddDays(-60).UtcTicks,
            Attributes: FileAttributes.Normal,
            ExtensionId: extTable.GetOrAddId("manual.pdf")));

        // 3. 200-day old archive (120 MB)
        docsFolder.AddFile(new FileRecord(
            Name: "backup.zip",
            SizeBytes: 120L * 1024 * 1024,
            LastModifiedTicks: now.AddDays(-200).UtcTicks,
            LastAccessedTicks: now.AddDays(-200).UtcTicks,
            Attributes: FileAttributes.Normal,
            ExtensionId: extTable.GetOrAddId("backup.zip")));

        // 4. 500-day old source file (10 MB)
        codeFolder.AddFile(new FileRecord(
            Name: "legacy.cs",
            SizeBytes: 10L * 1024 * 1024,
            LastModifiedTicks: now.AddDays(-500).UtcTicks,
            LastAccessedTicks: now.AddDays(-500).UtcTicks,
            Attributes: FileAttributes.Normal,
            ExtensionId: extTable.GetOrAddId("legacy.cs")));

        var drive = new DriveDescriptor
        {
            VolumeId = "ABCD-1234",
            Label = "System",
            RootPath = @"C:\",
            FileSystem = "NTFS",
            TotalBytes = 100_000_000_000L,
            FreeBytes = 50_000_000_000L,
            Kind = DriveKind.Internal,
            IsWritable = true,
            IsReadOnly = false,
            IsLocked = false,
            HasRecycleBin = true,
            SupportsHardLinks = true
        };

        var session = new ScanSession(Guid.NewGuid(), drive, now, root, extTable);
        session.Complete(ScanSessionStatus.Completed, [], now);

        var sut = new StorageAnalyzer();
        var analysis = await sut.AnalyzeAsync(session, topFolderCount: 5, referenceTimeUtc: now);

        // Acceptance: Category totals sum to total scanned bytes
        analysis.CategoryUsages.Sum(c => c.TotalBytes).Should().Be(session.TotalBytesScanned);
        analysis.TotalScannedBytes.Should().Be(780L * 1024 * 1024);

        // Top folders ordered descending by size
        analysis.TopFolders.Select(f => f.FolderName).Should().ContainInOrder("Videos", "Documents", "Source");
        analysis.TopFolders[0].TotalBytes.Should().Be(600L * 1024 * 1024);
        analysis.TopFolders[1].TotalBytes.Should().Be(170L * 1024 * 1024);
        analysis.TopFolders[2].TotalBytes.Should().Be(10L * 1024 * 1024);

        // Age buckets match the 4 files
        analysis.AgeBuckets.Single(b => b.Bucket == FileAgeBucket.Under30Days).ModifiedFileCount.Should().Be(1);
        analysis.AgeBuckets.Single(b => b.Bucket == FileAgeBucket.Days30To90).ModifiedFileCount.Should().Be(1);
        analysis.AgeBuckets.Single(b => b.Bucket == FileAgeBucket.Days90To365).ModifiedFileCount.Should().Be(1);
        analysis.AgeBuckets.Single(b => b.Bucket == FileAgeBucket.Over1Year).ModifiedFileCount.Should().Be(1);

        // Query large files with threshold >= 100 MB
        var over100Mb = await sut.QueryLargeFilesAsync(session, 100L * 1024 * 1024, referenceTimeUtc: now);
        over100Mb.Select(f => f.Name).Should().Equal("capture.mp4", "backup.zip");
    }

    [Fact]
    public void InMemoryCleanupBasket_ShouldTrackItemsAndTotalBytes()
    {
        var sut = new InMemoryCleanupBasket();
        var item1 = new CleanupBasketItem(@"C:\Videos\a.mp4", "a.mp4", @"C:\Videos", 500_000, DateTime.UtcNow, "LargeFiles");
        var item2 = new CleanupBasketItem(@"C:\Videos\b.mp4", "b.mp4", @"C:\Videos", 300_000, DateTime.UtcNow, "LargeFiles");

        sut.AddOrUpdate(item1);
        sut.AddOrUpdate(item2);

        sut.Count.Should().Be(2);
        sut.TotalBytes.Should().Be(800_000);
        sut.Contains(@"c:\videos\a.mp4").Should().BeTrue();

        sut.Remove(@"C:\Videos\a.mp4").Should().BeTrue();
        sut.Count.Should().Be(1);
        sut.TotalBytes.Should().Be(300_000);

        sut.Clear();
        sut.Count.Should().Be(0);
        sut.TotalBytes.Should().Be(0);
    }
}

