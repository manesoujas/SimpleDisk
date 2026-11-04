using FluentAssertions;
using SimpleDisk.Core.Categorization;
using SimpleDisk.Core.Enums;
using SimpleDisk.Core.Indexing;

namespace SimpleDisk.Core.Tests;

public sealed class FileCategoryMapTests
{
    [Theory]
    [InlineData(".pdf", FileCategory.Documents)]
    [InlineData("DOCX", FileCategory.Documents)]
    [InlineData(".png", FileCategory.Images)]
    [InlineData(".heic", FileCategory.Images)]
    [InlineData(".mp4", FileCategory.Video)]
    [InlineData(".mkv", FileCategory.Video)]
    [InlineData(".mp3", FileCategory.Audio)]
    [InlineData(".flac", FileCategory.Audio)]
    [InlineData(".zip", FileCategory.Archives)]
    [InlineData(".7z", FileCategory.Archives)]
    [InlineData(".msi", FileCategory.Installers)]
    [InlineData(".iso", FileCategory.Installers)]
    [InlineData(".cs", FileCategory.CodeDev)]
    [InlineData(".json", FileCategory.CodeDev)]
    [InlineData(".vhdx", FileCategory.DatabasesVirtualDisks)]
    [InlineData(".sqlite", FileCategory.DatabasesVirtualDisks)]
    [InlineData(".unknownext", FileCategory.SystemOther)]
    [InlineData("", FileCategory.SystemOther)]
    public void ClassifyExtension_ShouldMapExpectedFileCategory(string extension, FileCategory expected)
    {
        var actual = FileCategoryMap.ClassifyExtension(extension);

        actual.Should().Be(expected);
        FileCategoryMap.GetDisplayName(actual).Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void BuildExtensionIdLookup_ShouldProduceFastArrayMatchingClassifyExtension()
    {
        var table = new ExtensionTable();
        var pdfId = table.GetOrAddId("report.pdf");
        var mp4Id = table.GetOrAddId("movie.mp4");
        var csId = table.GetOrAddId("Program.cs");
        var unknownId = table.GetOrAddId("README");

        var lookup = FileCategoryMap.BuildExtensionIdLookup(table);

        lookup[pdfId].Should().Be(FileCategory.Documents);
        lookup[mp4Id].Should().Be(FileCategory.Video);
        lookup[csId].Should().Be(FileCategory.CodeDev);
        lookup[unknownId].Should().Be(FileCategory.SystemOther);
    }
}

