using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Application.Models;
using SimpleDisk.Application.Services;
using SimpleDisk.Infrastructure;

namespace SimpleDisk.Application.Tests;

public sealed class NavigationAndSettingsTests
{
    [Fact]
    public void NavigationService_ShouldStartAtDashboard_AndNotifyOnNavigation()
    {
        var sut = new NavigationService();
        var navigatedPages = new List<AppPage>();
        sut.Navigated += (_, page) => navigatedPages.Add(page);

        sut.CurrentPage.Should().Be(AppPage.Dashboard);

        foreach (var target in Enum.GetValues<AppPage>())
        {
            var result = sut.NavigateTo(target);
            result.Should().BeTrue();
            sut.CurrentPage.Should().Be(target);
        }

        navigatedPages.Should().BeEquivalentTo(Enum.GetValues<AppPage>(), options => options.WithStrictOrdering());
    }

    [Fact]
    public void NavigationService_ShouldReturnFalse_ForUndefinedPageValue()
    {
        var sut = new NavigationService();
        var eventRaised = false;
        sut.Navigated += (_, _) => eventRaised = true;

        var result = sut.NavigateTo((AppPage)999);

        result.Should().BeFalse();
        eventRaised.Should().BeFalse();
        sut.CurrentPage.Should().Be(AppPage.Dashboard);
    }

    [Fact]
    public async Task SqliteSettingsService_ShouldPersistSettingsAndWindowBoundsAcrossRestarts()
    {
        var tempDbPath = Path.Combine(Path.GetTempPath(), $"simpledisk_test_{Guid.NewGuid():N}.db");

        try
        {
            // First session: initialize defaults and save updated settings
            await using (var provider1 = BuildServiceProvider(tempDbPath))
            {
                var settingsService1 = provider1.GetRequiredService<ISettingsService>();
                var defaults = await settingsService1.GetSettingsAsync();

                defaults.Theme.Should().Be("Dark");
                defaults.IncludeNetworkDrives.Should().BeFalse();
                defaults.LargeFileThresholdMb.Should().Be(500);

                defaults.IncludeNetworkDrives = true;
                defaults.LargeFileThresholdMb = 1024;
                defaults.WindowLeft = 140;
                defaults.WindowTop = 95;
                defaults.WindowWidth = 1360;
                defaults.WindowHeight = 840;

                await settingsService1.SaveSettingsAsync(defaults);
            }

            // Second session (simulating app restart): verify settings & window bounds survived
            await using (var provider2 = BuildServiceProvider(tempDbPath))
            {
                var settingsService2 = provider2.GetRequiredService<ISettingsService>();
                var reloaded = await settingsService2.GetSettingsAsync();

                reloaded.Theme.Should().Be("Dark");
                reloaded.IncludeNetworkDrives.Should().BeTrue();
                reloaded.LargeFileThresholdMb.Should().Be(1024);
                reloaded.WindowLeft.Should().Be(140);
                reloaded.WindowTop.Should().Be(95);
                reloaded.WindowWidth.Should().Be(1360);
                reloaded.WindowHeight.Should().Be(840);
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(tempDbPath))
            {
                File.Delete(tempDbPath);
            }
        }
    }

    private static ServiceProvider BuildServiceProvider(string databasePath)
    {
        var services = new ServiceCollection();
        services.AddSingleton(typeof(Microsoft.Extensions.Logging.ILogger<>), typeof(NullLogger<>));
        services.AddApplication();
        services.AddInfrastructure(customDatabasePath: databasePath);
        return services.BuildServiceProvider();
    }
}

