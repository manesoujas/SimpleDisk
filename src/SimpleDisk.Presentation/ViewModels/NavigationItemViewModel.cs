using CommunityToolkit.Mvvm.ComponentModel;
using SimpleDisk.Application.Models;
using Wpf.Ui.Controls;

namespace SimpleDisk.Presentation.ViewModels;

/// <summary>
/// Represents a sidebar navigation item in the shell window.
/// </summary>
public sealed partial class NavigationItemViewModel : ObservableObject
{
    [ObservableProperty]
    private bool _isSelected;

    public required AppPage Page { get; init; }

    public required string Title { get; init; }

    public required SymbolRegular Icon { get; init; }
}

