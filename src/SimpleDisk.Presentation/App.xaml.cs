using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using SimpleDisk.Application;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Application.Models;
using SimpleDisk.Infrastructure;
using SimpleDisk.Infrastructure.Logging;
using SimpleDisk.Infrastructure.Persistence;
using SimpleDisk.Presentation.Views;
using Wpf.Ui.Appearance;

namespace SimpleDisk.Presentation;

/// <summary>
/// Composition root and application lifecycle manager for SimpleDisk.
/// </summary>
public partial class App : System.Windows.Application
{
    // Named mutex prevents two instances from running simultaneously and potentially corrupting the shared SQLite database.
    private const string SingleInstanceMutexName = "SimpleDisk-SingleInstance-{A5B4C3D2-E1F0-9C8D-7E6F-4B3C2D1A0E9F}";
    private static Mutex? _singleInstanceMutex;

    private IHost? _host;

    public App()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnAppDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnStartup(e);

        // Single-instance guard: prevent running two copies at once.
        _singleInstanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var isNewInstance);
        if (!isNewInstance)
        {
            MessageBox.Show(
                "SimpleDisk is already running.\n\nCheck the taskbar to bring the existing window to the foreground.",
                "SimpleDisk — Already Running",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            _singleInstanceMutex.Dispose();
            Shutdown(0);
            return;
        }

        try
        {
            _host = Host.CreateDefaultBuilder(e.Args)
                .ConfigureAppConfiguration((_, config) =>
                {
                    config.SetBasePath(AppContext.BaseDirectory);
                    config.AddJsonFile("appsettings.json", optional: true, reloadOnChange: false);
                })
                .UseSerilog((context, _, loggerConfig) =>
                {
                    var configured = LoggingConfiguration.CreateLoggerConfiguration(context.Configuration);
                    Log.Logger = configured.CreateLogger();
                    loggerConfig
                        .MinimumLevel.Information()
                        .WriteTo.Logger(Log.Logger);
                })
                .ConfigureServices((context, services) =>
                {
                    services.AddApplication();
                    services.AddInfrastructure(context.Configuration);
                    services.AddPresentation();
                })
                .Build();

            await _host.StartAsync().ConfigureAwait(true);
            Log.Information("SimpleDisk host started successfully.");

            ApplicationThemeManager.Apply(ApplicationTheme.Dark);

            // Ensure default settings are initialized in SQLite on startup
            var settingsService = _host.Services.GetRequiredService<ISettingsService>();
            var settings = await settingsService.GetSettingsAsync().ConfigureAwait(true);

            var mainWindow = _host.Services.GetRequiredService<MainWindow>();
            MainWindow = mainWindow;
            mainWindow.Show();

            // Show first-run welcome safety notice once per installation
            if (!settings.HasSeenWelcomeScreen)
            {
                settings.HasSeenWelcomeScreen = true;
                await settingsService.SaveSettingsAsync(settings).ConfigureAwait(true);
                var welcome = new WelcomeWindow();
                welcome.Owner = mainWindow;
                welcome.ShowDialog();
            }

            if (e.Args.Contains("--smoke-test", StringComparer.OrdinalIgnoreCase))
            {
                await RunSmokeVerificationAsync(_host.Services, mainWindow).ConfigureAwait(true);
            }
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "SimpleDisk failed during startup.");
            var logsDir = AppDataPaths.GetLogsDirectory();
            MessageBox.Show(
                $"SimpleDisk could not start.\n\n{ex.GetType().Name}: {ex.Message}\n\nSee logs at:\n{logsDir}",
                "SimpleDisk — Startup Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        Log.Information("SimpleDisk shutting down.");

        if (_host is not null)
        {
            try
            {
                await _host.StopAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            }
            finally
            {
                _host.Dispose();
            }
        }

        // Release the single-instance mutex so a new instance can be launched immediately after exit.
        if (_singleInstanceMutex is not null)
        {
            try { _singleInstanceMutex.ReleaseMutex(); } catch (ApplicationException) { /* already released */ }
            _singleInstanceMutex.Dispose();
        }

        await Log.CloseAndFlushAsync().ConfigureAwait(false);
        base.OnExit(e);
    }

    private static async Task RunSmokeVerificationAsync(IServiceProvider services, MainWindow window)
    {
        var nav = services.GetRequiredService<INavigationService>();
        foreach (var page in Enum.GetValues<AppPage>())
        {
            nav.NavigateTo(page);
            await Task.Delay(40).ConfigureAwait(true);
        }

        // Deliberately trigger a dispatcher exception to verify global exception logging without crashing
        _ = window.Dispatcher.BeginInvoke(
            DispatcherPriority.ApplicationIdle,
            new Action(() =>
            {
                throw new InvalidOperationException("Smoke-test deliberate dispatcher exception.");
            }));

        await Task.Delay(150).ConfigureAwait(true);
        window.Close();
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error(e.Exception, "Unhandled UI dispatcher exception intercepted.");
        e.Handled = true;
    }

    private static void OnAppDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception exception)
        {
            Log.Fatal(exception, "Unhandled AppDomain exception (IsTerminating={IsTerminating}).", e.IsTerminating);
        }
        else
        {
            Log.Fatal("Unhandled non-CLS AppDomain exception (IsTerminating={IsTerminating}).", e.IsTerminating);
        }
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        Log.Error(e.Exception, "Unobserved background task exception intercepted.");
        e.SetObserved();
    }
}

