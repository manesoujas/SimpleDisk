using System.ComponentModel;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Presentation.ViewModels;
using Wpf.Ui.Controls;

namespace SimpleDisk.Presentation.Views;

/// <summary>
/// Shell window for SimpleDisk. Handles window placement persistence and OS drive hotplug messages.
/// </summary>
public partial class MainWindow : FluentWindow
{
    private const int WmDeviceChange = 0x0219;
    private const int DbtDeviceArrival = 0x8000;
    private const int DbtDeviceRemoveComplete = 0x8004;
    private const int DbtDevTypVolume = 0x00000002;
    private const int DevBroadcastVolumeMinBytes = 16;
    private const int DevBroadcastDeviceTypeOffset = 4;
    private const int DevBroadcastUnitMaskOffset = 12;

    private readonly ISettingsService _settingsService;
    private readonly IDriveService _driveService;
    private HwndSource? _hwndSource;

    public MainWindow(
        MainWindowViewModel viewModel,
        ISettingsService settingsService,
        IDriveService driveService)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _driveService = driveService ?? throw new ArgumentNullException(nameof(driveService));

        DataContext = viewModel;
        InitializeComponent();

        Loaded += OnLoadedAsync;
        Closing += OnClosing;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        var handle = new WindowInteropHelper(this).Handle;
        if (handle != nint.Zero)
        {
            _hwndSource = HwndSource.FromHwnd(handle);
            _hwndSource?.AddHook(WndProc);
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        if (_hwndSource is not null)
        {
            _hwndSource.RemoveHook(WndProc);
            _hwndSource = null;
        }

        base.OnClosed(e);
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == WmDeviceChange)
        {
            var eventCode = (int)wParam.ToInt64();
            if (eventCode is DbtDeviceArrival or DbtDeviceRemoveComplete && lParam != nint.Zero)
            {
                var headerSize = Marshal.ReadInt32(lParam, 0);
                if (headerSize >= DevBroadcastVolumeMinBytes)
                {
                    var deviceType = Marshal.ReadInt32(lParam, DevBroadcastDeviceTypeOffset);
                    if (deviceType == DbtDevTypVolume)
                    {
                        var unitMask = unchecked((uint)Marshal.ReadInt32(lParam, DevBroadcastUnitMaskOffset));
                        var driveLetter = ExtractDriveLetterFromMask(unitMask);
                        _driveService.NotifyTopologyChanged(driveLetter);
                    }
                }
            }
        }

        return nint.Zero;
    }

    private static char? ExtractDriveLetterFromMask(uint unitMask)
    {
        if (unitMask == 0)
        {
            return null;
        }

        var bitIndex = BitOperations.TrailingZeroCount(unitMask);
        return bitIndex is >= 0 and < 26
            ? (char)('A' + bitIndex)
            : null;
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
