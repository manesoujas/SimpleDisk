using FluentAssertions;
using SimpleDisk.Core.Analysis;
using SimpleDisk.Core.Enums;
using SimpleDisk.Core.Indexing;

namespace SimpleDisk.Core.Tests;

public sealed class TreemapAndSearchQueryTests
{
    [Fact]
    public void SquarifiedTreemapLayout_ShouldStayWithinBounds_PreserveTotalBytes_AndHaveValidDimensions()
    {
        var ext = new ExtensionTable();
        var mp4 = ext.GetOrAddId("a.mp4");
        var pdf = ext.GetOrAddId("a.pdf");
        var zip = ext.GetOrAddId("a.zip");

        var root = new FolderNode("Data", @"D:\Data");
        var videos = new FolderNode("Videos", @"D:\Data\Videos", root);
        videos.AddFile(new FileRecord("movie1.mp4", 600_000_000L, 0, 0, FileAttributes.Normal, mp4));
        videos.AddFile(new FileRecord("movie2.mp4", 400_000_000L, 0, 0, FileAttributes.Normal, mp4));
        root.AddSubfolder(videos);

        var docs = new FolderNode("Docs", @"D:\Data\Docs", root);
        docs.AddFile(new FileRecord("report.pdf", 250_000_000L, 0, 0, FileAttributes.Normal, pdf));
        root.AddSubfolder(docs);

        root.AddFile(new FileRecord("backup.zip", 150_000_000L, 0, 0, FileAttributes.Normal, zip));
        root.RecalculateAggregatesBottomUp();

        var tiles = SquarifiedTreemapLayout.BuildLayout(root, ext, viewportWidth: 800, viewportHeight: 400);

        tiles.Should().HaveCount(3);
        tiles.Sum(t => t.SizeBytes).Should().Be(root.TotalBytes);
        tiles.Sum(t => t.PercentageOfRoot).Should().BeApproximately(100.0, 0.01);

        var videosTile = tiles.Single(t => t.DisplayName == "Videos");
        videosTile.IsFolder.Should().BeTrue();
        videosTile.Category.Should().Be(FileCategory.Video);

        foreach (var tile in tiles)
        {
            tile.X.Should().BeGreaterThanOrEqualTo(0);
            tile.Y.Should().BeGreaterThanOrEqualTo(0);
            tile.Width.Should().BeGreaterThan(0);
            tile.Height.Should().BeGreaterThan(0);
            (tile.X + tile.Width).Should().BeLessThanOrEqualTo(800.1);
            (tile.Y + tile.Height).Should().BeLessThanOrEqualTo(400.1);
            double.IsNaN(tile.X).Should().BeFalse();
            double.IsNaN(tile.Width).Should().BeFalse();
        }
    }

    [Fact]
    public void SquarifiedTreemapLayout_ShouldAggregateSmallTailItemsIntoOtherTile()
    {
        var ext = new ExtensionTable();
        var bin = ext.GetOrAddId("a.bin");
        var root = new FolderNode("Many", @"D:\Many");

        root.AddFile(new FileRecord("huge.bin", 10_000_000L, 0, 0, FileAttributes.Normal, bin));
        for (var i = 0; i < 30; i++)
        {
            root.AddFile(new FileRecord($"tiny_{i}.bin", 1_000L, 0, 0, FileAttributes.Normal, bin));
        }

        root.RecalculateAggregatesBottomUp();

        var tiles = SquarifiedTreemapLayout.BuildLayout(
            root,
            ext,
            viewportWidth: 600,
            viewportHeight: 300,
            options: new TreemapOptions(MaxTiles: 10, MinTileAreaPx: 200));

        tiles.Should().ContainSingle(t => t.IsAggregatedOther);
        tiles.Count.Should().BeLessThanOrEqualTo(10);
        tiles.Sum(t => t.SizeBytes).Should().Be(root.TotalBytes);
    }

    [Fact]
    public void SquarifiedTreemapLayout_ShouldReturnEmpty_ForZeroViewportOrEmptyFolder()
    {
        var ext = new ExtensionTable();
        var root = new FolderNode("Empty", @"D:\Empty");
        root.RecalculateAggregatesBottomUp();

        SquarifiedTreemapLayout.BuildLayout(root, ext, 800, 400).Should().BeEmpty();
        SquarifiedTreemapLayout.BuildLayout(root, ext, 0, 400).Should().BeEmpty();
        SquarifiedTreemapLayout.BuildLayout(root, ext, double.NaN, 400).Should().BeEmpty();
    }

    [Fact]
    public void FileSearchQuery_ShouldParseAndMatchCombinedFilters()
    {
        var now = new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);
        var query = FileSearchQuery.Parse("backup ext:mp4,mkv cat:video >100MB older:90d");

        query.IsEmpty.Should().BeFalse();
        query.TextTerms.Should().ContainSingle().Which.Should().Be("backup");
        query.Extensions.Should().Contain([".mp4", ".mkv"]);
        query.Categories.Should().Contain(FileCategory.Video);
        query.MinSizeBytes.Should().Be((100L * 1024 * 1024) + 1);
        query.OlderThan.Should().Be(TimeSpan.FromDays(90));

        // Matches all criteria
        query.Matches(
            fileName: "holiday_backup.mp4",
            folderPath: @"D:\Videos",
            extension: ".mp4",
            sizeBytes: 250L * 1024 * 1024,
            category: FileCategory.Video,
            lastModifiedUtc: now.AddDays(-120),
            referenceTimeUtc: now).Should().BeTrue();

        // Fails age filter (too recent)
        query.Matches(
            fileName: "holiday_backup.mp4",
            folderPath: @"D:\Videos",
            extension: ".mp4",
            sizeBytes: 250L * 1024 * 1024,
            category: FileCategory.Video,
            lastModifiedUtc: now.AddDays(-10),
            referenceTimeUtc: now).Should().BeFalse();

        // Fails size filter
        query.Matches(
            fileName: "holiday_backup.mp4",
            folderPath: @"D:\Videos",
            extension: ".mp4",
            sizeBytes: 50L * 1024 * 1024,
            category: FileCategory.Video,
            lastModifiedUtc: now.AddDays(-120),
            referenceTimeUtc: now).Should().BeFalse();
    }

    [Fact]
    public void FileSearchQuery_ShouldSupportSizeRangeAndWildcards()
    {
        var now = new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);
        var query = FileSearchQuery.Parse("ubuntu*.iso 500MB..4GB");

        query.Matches("ubuntu-24.04-desktop.iso", @"D:\ISOs", ".iso", 2L * 1024 * 1024 * 1024, FileCategory.Archives, now, now)
            .Should().BeTrue();

        query.Matches("fedora-41.iso", @"D:\ISOs", ".iso", 2L * 1024 * 1024 * 1024, FileCategory.Archives, now, now)
            .Should().BeFalse();

        query.Matches("ubuntu-mini.iso", @"D:\ISOs", ".iso", 100L * 1024 * 1024, FileCategory.Archives, now, now)
            .Should().BeFalse();

        FileSearchQuery.MatchesWildcard("IMG_2026_01.JPG", "img_????_01.jpg").Should().BeTrue();
        FileSearchQuery.MatchesWildcard("IMG_2026_01.JPG", "img_???_01.jpg").Should().BeFalse();
    }
}
