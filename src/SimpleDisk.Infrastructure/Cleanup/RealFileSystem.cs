using Microsoft.VisualBasic.FileIO;
using SimpleDisk.Application.Abstractions;

namespace SimpleDisk.Infrastructure.Cleanup;

/// <summary>
/// Windows file system adapter used exclusively by <see cref="SimpleDisk.Application.Services.SafeCleanupExecutor"/>.
/// </summary>
public sealed class RealFileSystem : IFileSystem
{
    public bool DirectoryExists(string path) =>
        !string.IsNullOrWhiteSpace(path) && Directory.Exists(path);

    public bool FileExists(string path) =>
        !string.IsNullOrWhiteSpace(path) && File.Exists(path);

    public void CreateDirectory(string path)
    {
        if (!string.IsNullOrWhiteSpace(path))
        {
            Directory.CreateDirectory(path);
        }
    }

    public FileMetadataSnapshot GetFileMetadata(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return new FileMetadataSnapshot(false, 0, 0, false, false);
        }

        try
        {
            if (Directory.Exists(path))
            {
                var dirInfo = new DirectoryInfo(path);
                var isReparse = (dirInfo.Attributes & FileAttributes.ReparsePoint) != 0;
                return new FileMetadataSnapshot(
                    dirInfo.Exists,
                    0,
                    new DateTimeOffset(dirInfo.LastWriteTimeUtc, TimeSpan.Zero).UtcTicks,
                    IsReparsePoint: isReparse,
                    IsLocked: false);
            }

            var fileInfo = new FileInfo(path);
            if (!fileInfo.Exists)
            {
                return new FileMetadataSnapshot(false, 0, 0, false, false);
            }

            var isReparsePoint = (fileInfo.Attributes & FileAttributes.ReparsePoint) != 0;
            var isLocked = IsFileLocked(path);

            return new FileMetadataSnapshot(
                true,
                fileInfo.Length,
                new DateTimeOffset(fileInfo.LastWriteTimeUtc, TimeSpan.Zero).UtcTicks,
                IsReparsePoint: isReparsePoint,
                IsLocked: isLocked);
        }
        catch
        {
            return new FileMetadataSnapshot(false, 0, 0, false, false);
        }
    }

    public void SendFileToRecycleBin(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (Directory.Exists(path))
        {
            FileSystem.DeleteDirectory(
                path,
                UIOption.OnlyErrorDialogs,
                RecycleOption.SendToRecycleBin,
                UICancelOption.ThrowException);
            return;
        }

        FileSystem.DeleteFile(
            path,
            UIOption.OnlyErrorDialogs,
            RecycleOption.SendToRecycleBin,
            UICancelOption.ThrowException);
    }

    public void MoveFileSameVolume(
        string sourcePath,
        string destinationPath,
        bool hideQuarantineRoot,
        string quarantineRootPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);

        if (!string.IsNullOrWhiteSpace(quarantineRootPath))
        {
            var rootDir = Directory.CreateDirectory(quarantineRootPath);
            if (hideQuarantineRoot && (rootDir.Attributes & FileAttributes.Hidden) == 0)
            {
                try
                {
                    rootDir.Attributes |= FileAttributes.Hidden;
                }
                catch
                {
                    // Ignore if filesystem does not support hidden attribute
                }
            }
        }

        var parent = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrWhiteSpace(parent))
        {
            Directory.CreateDirectory(parent);
        }

        if (Directory.Exists(sourcePath))
        {
            Directory.Move(sourcePath, destinationPath);
            return;
        }

        File.Move(sourcePath, destinationPath, overwrite: false);
    }

    public void PermanentlyDeleteFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: false);
            return;
        }

        var attributes = File.GetAttributes(path);
        if ((attributes & FileAttributes.ReadOnly) != 0)
        {
            File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
        }

        File.Delete(path);
    }

    private static bool IsFileLocked(string fullPath)
    {
        try
        {
            using var stream = new FileStream(
                fullPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            return false;
        }
        catch (IOException)
        {
            return true;
        }
        catch
        {
            return false;
        }
    }
}
