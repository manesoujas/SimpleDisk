using Microsoft.Extensions.DependencyInjection;
using SimpleDisk.Presentation.ViewModels;
using SimpleDisk.Presentation.Views;

namespace SimpleDisk.Presentation;

public static class DependencyInjection
{
    /// <summary>
    /// Registers Presentation ViewModels and Shell Window.
    /// </summary>
    public static IServiceCollection AddPresentation(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<DashboardViewModel>();
        services.AddSingleton<StorageAnalyzerViewModel>();
        services.AddSingleton<DuplicateFinderViewModel>();
        services.AddSingleton<LargeFilesViewModel>();
        services.AddSingleton<JunkFilesViewModel>();
        services.AddSingleton<CleanupAssistantViewModel>();
        services.AddSingleton<ScanHistoryViewModel>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<MainWindowViewModel>();
        services.AddSingleton<MainWindow>();

        return services;
    }
}

