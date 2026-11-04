namespace SimpleDisk.Infrastructure.Persistence;

/// <summary>
/// Resolves standard local application data paths for SimpleDisk.
/// </summary>
public static class AppDataPaths
{
    public const string AppFolderName = "SimpleDisk";
    public const string DatabaseFileName = "simpledisk.db";
    public const string LogsFolderName = "logs";

    public static string GetAppDataDirectory()
    {
        var basePath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var directory = Path.Combine(basePath, AppFolderName);
        Directory.CreateDirectory(directory);
        return directory;
    }

    public static string GetLogsDirectory()
    {
        var logsDir = Path.Combine(GetAppDataDirectory(), LogsFolderName);
        Directory.CreateDirectory(logsDir);
        return logsDir;
    }

    public static string GetDatabasePath()
    {
        return Path.Combine(GetAppDataDirectory(), DatabaseFileName);
    }
}

