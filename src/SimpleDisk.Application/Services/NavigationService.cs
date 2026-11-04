using SimpleDisk.Application.Abstractions;
using SimpleDisk.Application.Models;

namespace SimpleDisk.Application.Services;

/// <summary>
/// Default implementation of <see cref="INavigationService"/> for ViewModel-driven page navigation.
/// </summary>
public sealed class NavigationService : INavigationService
{
    public AppPage CurrentPage { get; private set; } = AppPage.Dashboard;

    public event EventHandler<AppPage>? Navigated;

    public bool NavigateTo(AppPage page)
    {
        if (!Enum.IsDefined(page))
        {
            return false;
        }

        CurrentPage = page;
        Navigated?.Invoke(this, page);
        return true;
    }
}

