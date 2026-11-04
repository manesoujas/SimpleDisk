using FluentAssertions;
using SimpleDisk.Core.Indexing;
using SimpleDisk.Core.Policies;

namespace SimpleDisk.Core.Tests;

public sealed class FolderIndexTests
{
    [Fact]
    public void FolderNode_RecalculateAggregatesBottomUp_ShouldMatchExactSumOfAllFilesInSubtree()
    {
        var extTable = new ExtensionTable();
        var root = new FolderNode("Root", @"C:\TestRoot");
        var docs = new FolderNode("Docs", @"C:\TestRoot\Docs", root);
        var photos = new FolderNode("Photos", @"C:\TestRoot\Docs\Photos", docs);
        var logs = new FolderNode("Logs", @"C:\TestRoot\Logs", root);

        root.AddSubfolder(docs);
        docs.AddSubfolder(photos);
        root.AddSubfolder(logs);

        root.AddFile(new FileRecord("readme.txt", 1_000, 100, 100, FileAttributes.Normal, extTable.GetOrAddId("readme.txt")));
        docs.AddFile(new FileRecord("spec.pdf", 25_000, 100, 100, FileAttributes.Normal, extTable.GetOrAddId("spec.pdf")));
        docs.AddFile(new FileRecord("notes.md", 4_000, 100, 100, FileAttributes.Normal, extTable.GetOrAddId("notes.md")));
        photos.AddFile(new FileRecord("img1.jpg", 150_000, 100, 100, FileAttributes.Normal, extTable.GetOrAddId("img1.jpg")));
        photos.AddFile(new FileRecord("img2.jpg", 250_000, 100, 100, FileAttributes.Normal, extTable.GetOrAddId("img2.jpg")));
        logs.AddFile(new FileRecord("app.log", 10_000, 100, 100, FileAttributes.Normal, extTable.GetOrAddId("app.log")));

        root.RecalculateAggregatesBottomUp();

        photos.OwnFilesBytes.Should().Be(400_000);
        photos.TotalBytes.Should().Be(400_000);
        photos.TotalFileCount.Should().Be(2);
        photos.TotalFolderCount.Should().Be(0);

        docs.OwnFilesBytes.Should().Be(29_000);
        docs.TotalBytes.Should().Be(429_000);
        docs.TotalFileCount.Should().Be(4);
        docs.TotalFolderCount.Should().Be(1);

        logs.OwnFilesBytes.Should().Be(10_000);
        logs.TotalBytes.Should().Be(10_000);
        logs.TotalFileCount.Should().Be(1);
        logs.TotalFolderCount.Should().Be(0);

        root.OwnFilesBytes.Should().Be(1_000);
        root.TotalBytes.Should().Be(440_000);
        root.TotalFileCount.Should().Be(6);
        root.TotalFolderCount.Should().Be(3);
    }

    [Fact]
    public void FolderNode_RecalculateAggregatesBottomUp_ShouldHandleDeepNestingWithoutStackOverflow()
    {
        var root = new FolderNode("Root", @"C:\DeepRoot");
        var current = root;
        const int depth = 2500;

        for (var i = 1; i <= depth; i++)
        {
            var next = new FolderNode($"L{i}", $@"C:\DeepRoot\L{i}", current);
            next.AddFile(new FileRecord($"f{i}.bin", 100, 0, 0, FileAttributes.Normal, 0));
            current.AddSubfolder(next);
            current = next;
        }

        root.RecalculateAggregatesBottomUp();

        root.TotalFolderCount.Should().Be(depth);
        root.TotalFileCount.Should().Be(depth);
        root.TotalBytes.Should().Be(depth * 100L);
    }

    [Fact]
    public void ExtensionTable_ShouldInternCaseInsensitively_AndDetectCloudPlaceholders()
    {
        var table = new ExtensionTable();

        var id1 = table.GetOrAddId("Report.PDF");
        var id2 = table.GetOrAddId("invoice.pdf");
        var idEmpty = table.GetOrAddId("Makefile");

        id1.Should().Be(id2);
        idEmpty.Should().Be(ExtensionTable.EmptyExtensionId);
        table.GetExtension(id1).Should().Be(".pdf");

        var cloudFile = new FileRecord("onedrive.docx", 5000, 0, 0, (FileAttributes)0x00400000, id1);
        var localFile = new FileRecord("local.docx", 5000, 0, 0, FileAttributes.Normal, id1);

        cloudFile.IsCloudPlaceholder.Should().BeTrue();
        localFile.IsCloudPlaceholder.Should().BeFalse();
    }

    [Fact]
    public void ProtectedPathPolicy_ShouldProtectExtendedLengthPrefixPaths()
    {
        var policy = new ProtectedPathPolicy();

        policy.IsProtected(@"\\?\C:\Windows\System32\ntoskrnl.exe", out var reason).Should().BeTrue();
        reason.Should().NotBeNullOrWhiteSpace();
    }
}

