using Microsoft.Extensions.DependencyInjection;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Application.Services;
using SimpleDisk.Core.Policies;

namespace SimpleDisk.Application;

public static class DependencyInjection
{
    /// <summary>
    /// Registers Core domain policies and Application services.
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<IProtectedPathPolicy, ProtectedPathPolicy>();
        services.AddSingleton<INavigationService, NavigationService>();
        services.AddSingleton<IStorageAnalyzer, StorageAnalyzer>();
        services.AddSingleton<ICleanupBasket, InMemoryCleanupBasket>();

        return services;
    }
}
