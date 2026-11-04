using System.Globalization;
using Microsoft.Extensions.Configuration;
using Serilog;
using Serilog.Events;
using SimpleDisk.Infrastructure.Persistence;

namespace SimpleDisk.Infrastructure.Logging;

/// <summary>
/// Configures local-only rolling file logging using Serilog.
/// </summary>
public static class LoggingConfiguration
{
    public static LoggerConfiguration CreateLoggerConfiguration(
        IConfiguration? configuration = null,
        string? customLogDirectory = null)
    {
        var logsDirectory = string.IsNullOrWhiteSpace(customLogDirectory)
            ? AppDataPaths.GetLogsDirectory()
            : customLogDirectory;

        Directory.CreateDirectory(logsDirectory);
        var logFilePath = Path.Combine(logsDirectory, "simpledisk-.log");

        var loggerConfig = new LoggerConfiguration()
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
            .MinimumLevel.Override("System", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .WriteTo.File(
                path: logFilePath,
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14,
                shared: true,
                formatProvider: CultureInfo.InvariantCulture,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}");

        if (configuration is not null)
        {
            loggerConfig.ReadFrom.Configuration(configuration);
        }

        return loggerConfig;
    }
}

