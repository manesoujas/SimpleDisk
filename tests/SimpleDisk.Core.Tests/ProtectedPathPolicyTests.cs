using FluentAssertions;
using SimpleDisk.Core.Entities;
using SimpleDisk.Core.Policies;

namespace SimpleDisk.Core.Tests;

public sealed class ProtectedPathPolicyTests
{
    private readonly ProtectedPathPolicy _sut = new();

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(@"C:\")]
    [InlineData(@"D:\")]
    [InlineData(@"C:\Windows")]
    [InlineData(@"C:\Windows\System32\kernel32.dll")]
    [InlineData(@"C:\Program Files")]
    [InlineData(@"C:\Program Files\Common Files")]
    [InlineData(@"C:\Program Files (x86)\Microsoft")]
    [InlineData(@"C:\System Volume Information")]
    [InlineData(@"E:\System Volume Information\IndexerVolumeGuid")]
    [InlineData(@"C:\$Recycle.Bin")]
    [InlineData(@"D:\$Recycle.Bin\S-1-5-21")]
    [InlineData(@"C:\pagefile.sys")]
    [InlineData(@"C:\hiberfil.sys")]
    [InlineData(@"C:\swapfile.sys")]
    [InlineData(@"C:\bootmgr")]
    [InlineData(@"C:\ProgramData")]
    [InlineData(@"C:\ProgramData\Microsoft\Windows Defender")]
    [InlineData(@"C:\Users")]
    [InlineData(@"C:\Users\StandardUser")]
    [InlineData(@"C:\Users\StandardUser\AppData")]
    [InlineData(@"C:\Users\StandardUser\AppData\Local")]
    [InlineData(@"C:\Users\StandardUser\AppData\Roaming")]
    [InlineData(@"C:\Users\StandardUser\AppData\LocalLow")]
    public void IsProtected_ShouldReturnTrue_ForProtectedSystemAndProfilePaths(string path)
    {
        var isProtected = _sut.IsProtected(path, out var reason);

        isProtected.Should().BeTrue($"path '{path}' must be protected from cleanup");
        reason.Should().NotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData(@"C:\Users\StandardUser\Downloads\installer.iso")]
    [InlineData(@"C:\Users\StandardUser\Documents\video.mp4")]
    [InlineData(@"C:\Users\StandardUser\AppData\Local\Temp\temp_cache_01.tmp")]
    [InlineData(@"C:\Users\StandardUser\AppData\Local\SomeApp\Cache\data.bin")]
    [InlineData(@"D:\Media\Movies\sample.mkv")]
    public void IsProtected_ShouldReturnFalse_ForEligibleUserAndCacheSubpaths(string path)
    {
        var isProtected = _sut.IsProtected(path, out var reason);

        isProtected.Should().BeFalse($"path '{path}' should not be blocked by root protection rules");
        reason.Should().BeNull();
    }

    [Fact]
    public void CoreAssembly_ShouldHaveZeroExternalProjectOrPackageDependencies()
    {
        var coreAssembly = typeof(AppSettings).Assembly;
        var referencedNames = coreAssembly.GetReferencedAssemblies()
            .Select(a => a.Name ?? string.Empty)
            .ToList();

        referencedNames.Should().NotContain(name => name.StartsWith("SimpleDisk.", StringComparison.OrdinalIgnoreCase));
        referencedNames.Should().NotContain(name => name.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.OrdinalIgnoreCase));
        referencedNames.Should().NotContain(name => name.StartsWith("Wpf.Ui", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void AppSettings_ShouldHaveExpectedDefaultsAndNormalizeInvariants()
    {
        var settings = new AppSettings();

        settings.Theme.Should().Be("Dark");
        settings.IncludeNetworkDrives.Should().BeFalse();
        settings.LargeFileThresholdMb.Should().Be(500);
        settings.LargeFileThresholdBytes.Should().Be(500L * 1024L * 1024L);

        settings.Theme = "Light";
        settings.LargeFileThresholdMb = -10;
        settings.WindowWidth = 200;
        settings.WindowHeight = 100;

        settings.Normalize();

        settings.Theme.Should().Be("Dark");
        settings.LargeFileThresholdMb.Should().Be(500);
        settings.WindowWidth.Should().Be(AppSettings.DefaultWindowWidth);
        settings.WindowHeight.Should().Be(AppSettings.DefaultWindowHeight);
    }
}

