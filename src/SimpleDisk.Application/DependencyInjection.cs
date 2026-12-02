using Microsoft.Extensions.DependencyInjection;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Application.Recommendations;
using SimpleDisk.Application.Services;
using SimpleDisk.Core.Policies;

namespace SimpleDisk.Application;

public static class DependencyInjection
{
    /// <summary>
    /// Registers Core domain policies and Application services, recommendation rules, cleanup engine, and report exporters.
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<IProtectedPathPolicy, ProtectedPathPolicy>();
        services.AddSingleton<INavigationService, NavigationService>();
        services.AddSingleton<IFeatureGate, DefaultFeatureGate>();
        services.AddSingleton<IStorageAnalyzer, StorageAnalyzer>();
        services.AddSingleton<IFileSearchService, InMemoryFileSearchService>();
        services.AddSingleton<ICleanupBasket, InMemoryCleanupBasket>();

        // Register all allowlist-based recommendation rules
        services.AddSingleton<IRecommendationRule, UserTempFilesRule>();
        services.AddSingleton<IRecommendationRule, BrowserCacheRule>();
        services.AddSingleton<IRecommendationRule, ThumbnailIconCacheRule>();
        services.AddSingleton<IRecommendationRule, UserCrashDumpsRule>();
        services.AddSingleton<IRecommendationRule, PartialDownloadsRule>();
        services.AddSingleton<IRecommendationRule, OldInstallersInDownloadsRule>();
        services.AddSingleton<IRecommendationRule, OldUserLogsRule>();
        services.AddSingleton<IRecommendationRule, BackupLeftoversRule>();
        services.AddSingleton<IRecommendationRule, EmptyFoldersRule>();
        services.AddSingleton<IRecommendationRule, RemovableDriveJunkRule>();
        services.AddSingleton<IRecommendationRule, DuplicateFilesRecommendationRule>();
        services.AddSingleton<IRecommendationRule, StaleLargeFilesRule>();
        services.AddSingleton<IRecommendationRule, NodeModulesRule>();
        services.AddSingleton<IRecommendationRule, DotNetBuildArtifactsRule>();
        services.AddSingleton<IRecommendationRule, PythonPycacheRule>();
        services.AddSingleton<IRecommendationRule, SteamShaderCacheRule>();
        services.AddSingleton<IRecommendationRule, CleanupBasketRecommendationRule>();

        services.AddSingleton<IRecommendationEngine, RecommendationEngine>();
        services.AddSingleton<ICleanupExecutor, SafeCleanupExecutor>();
        services.AddSingleton<IStorageInsightEngine, StorageInsightEngine>();
        services.AddSingleton<IReportExporter, ReportExporter>();

        return services;
    }
}
