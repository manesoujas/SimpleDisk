using SimpleDisk.Core.Entities;

namespace SimpleDisk.Application.Abstractions;

/// <summary>
/// Manages persistent application settings and window state.
/// </summary>
public interface ISettingsService
{
    /// <summary>
    /// Loads the persisted settings, creating default settings if none exist.
    /// </summary>
    Task<AppSettings> GetSettingsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Persists the updated settings.
    /// </summary>
    Task SaveSettingsAsync(AppSettings settings, CancellationToken cancellationToken = default);
}

