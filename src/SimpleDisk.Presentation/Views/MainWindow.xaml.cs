using System.ComponentModel;
using System.Windows;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Presentation.ViewModels;
using Wpf.Ui.Controls;

namespace SimpleDisk.Presentation.Views;

/// <summary>
/// Shell window for SimpleDisk. Handles window placement persistence only.
/// </summary>
public partial class MainWindow : FluentWindow
{
    private readonly ISettingsService _settingsService;

    public MainWindow(
        MainWindowViewModel viewModel,
        ISettingsService settingsService)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));

        DataContext = viewModel;
        InitializeComponent();

        Loaded += OnLoadedAsync;
        Closing += OnClosing;
    }

    private async void OnLoadedAsync(object sender, RoutedEventArgs e)
    {
        var settings = await _settingsService.GetSettingsAsync().ConfigureAwait(true);

        if (settings.WindowWidth >= MinWidth)
        {
            Width = settings.WindowWidth;
        }

        if (settings.WindowHeight >= MinHeight)
        {
            Height = settings.WindowHeight;
        }

        if (settings.WindowLeft.HasValue && settings.WindowTop.HasValue &&
            IsWithinVirtualScreen(settings.WindowLeft.Value, settings.WindowTop.Value, Width, Height))
        {
            Left = settings.WindowLeft.Value;
            Top = settings.WindowTop.Value;
        }
        else
        {
            Left = Math.Max(0, (SystemParameters.WorkArea.Width - Width) / 2);
            Top = Math.Max(0, (SystemParameters.WorkArea.Height - Height) / 2);
        }

        if (settings.IsWindowMaximized)
        {
            WindowState = WindowState.Maximized;
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        var isMaximized = WindowState == WindowState.Maximized;
        var bounds = isMaximized ? RestoreBounds : new Rect(Left, Top, Width, Height);

        // Persist window bounds synchronously before application shutdown completes
        Task.Run(async () =>
        {
            var settings = await _settingsService.GetSettingsAsync().ConfigureAwait(false);
            settings.IsWindowMaximized = isMaximized;

            if (!bounds.IsEmpty && bounds.Width >= MinWidth && bounds.Height >= MinHeight)
            {
                settings.WindowLeft = bounds.Left;
                settings.WindowTop = bounds.Top;
                settings.WindowWidth = bounds.Width;
                settings.WindowHeight = bounds.Height;
            }

            await _settingsService.SaveSettingsAsync(settings).ConfigureAwait(false);
        }).GetAwaiter().GetResult();
    }

    private static bool IsWithinVirtualScreen(double left, double top, double width, double height)
    {
        var virtualLeft = SystemParameters.VirtualScreenLeft;
        var virtualTop = SystemParameters.VirtualScreenTop;
        var virtualRight = virtualLeft + SystemParameters.VirtualScreenWidth;
        var virtualBottom = virtualTop + SystemParameters.VirtualScreenHeight;

        return left + 100 > virtualLeft &&
               top + 50 > virtualTop &&
               left < virtualRight - 100 &&
               top < virtualBottom - 50 &&
               width <= SystemParameters.VirtualScreenWidth &&
               height <= SystemParameters.VirtualScreenHeight;
    }
}

