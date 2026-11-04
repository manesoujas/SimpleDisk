using CommunityToolkit.Mvvm.ComponentModel;
using SimpleDisk.Application.Models;

namespace SimpleDisk.Presentation.ViewModels;

/// <summary>
/// Base ViewModel for all top-level navigable pages in SimpleDisk.
/// </summary>
public abstract partial class PageViewModelBase : ObservableObject
{
    protected PageViewModelBase(
        AppPage pageKey,
        string title,
        string description,
        string emptyStateTitle,
        string emptyStateMessage,
        string emptyStateHint)
    {
        PageKey = pageKey;
        Title = title;
        Description = description;
        EmptyStateTitle = emptyStateTitle;
        EmptyStateMessage = emptyStateMessage;
        EmptyStateHint = emptyStateHint;
    }

    public AppPage PageKey { get; }

    public string Title { get; }

    public string Description { get; }

    public string EmptyStateTitle { get; }

    public string EmptyStateMessage { get; }

    public string EmptyStateHint { get; }
}

