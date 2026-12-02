using System.Windows;
using Wpf.Ui.Controls;

namespace SimpleDisk.Presentation.Views;

/// <summary>
/// First-run safety notice window shown once when <see cref="Core.Entities.AppSettings.HasSeenWelcomeScreen"/> is false.
/// </summary>
public partial class WelcomeWindow : FluentWindow
{
    public WelcomeWindow()
    {
        InitializeComponent();
    }

    private void OnGetStartedClick(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
