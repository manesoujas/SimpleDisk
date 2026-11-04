using SimpleDisk.Application.Models;

namespace SimpleDisk.Application.Abstractions;

/// <summary>
/// ViewModel-first navigation service that decouples ViewModels from WPF Views.
/// </summary>
public interface INavigationService
{
    /// <summary>
    /// Gets the currently active page.
    /// </summary>
    AppPage CurrentPage { get; }

    /// <summary>
    /// Raised whenever navigation to a page succeeds.
    /// </summary>
    event EventHandler<AppPage>? Navigated;

    /// <summary>
    /// Navigates to the specified <see cref="AppPage"/>.
    /// </summary>
    bool NavigateTo(AppPage page);
}

