using SimpleDisk.Core.Enums;
using SimpleDisk.Core.Models;

namespace SimpleDisk.Infrastructure.Drives;

/// <summary>
/// Maps raw drive and Win32 volume properties into a capability-aware <see cref="DriveDescriptor"/>.
/// </summary>
public static class DriveCapabilityMapper
{
    public sealed record RawDriveSnapshot(
        string RootPath,
        DriveType DriveType,
        bool IsReady,
        string FallbackLabel,
        string FallbackFileSystem,
        long TotalBytes,
        long FreeBytes,
        bool HasRecycleBinFolderOnDisk,
        Win32VolumeInterop.VolumeMetadata VolumeMetadata);

    public static DriveDescriptor Map(RawDriveSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        var meta = snapshot.VolumeMetadata;
        var fileSystem = !string.IsNullOrWhiteSpace(meta.FileSystemName)
            ? meta.FileSystemName
            : (!string.IsNullOrWhiteSpace(snapshot.FallbackFileSystem) ? snapshot.FallbackFileSystem : "RAW");

        var label = !string.IsNullOrWhiteSpace(meta.VolumeName)
            ? meta.VolumeName
            : snapshot.FallbackLabel;

        var kind = DetermineDriveKind(snapshot.DriveType, snapshot.RootPath, fileSystem, snapshot.HasRecycleBinFolderOnDisk);

        var isLocked = !snapshot.IsReady &&
                       snapshot.DriveType is DriveType.Fixed or DriveType.Removable &&
                       (meta.LastWin32Error == Win32VolumeInterop.ErrorFveLockedVolume || !meta.Succeeded);

        var isReadOnlyFlag = (meta.FileSystemFlags & Win32VolumeInterop.FileReadOnlyVolume) != 0 ||
                             kind == DriveKind.Optical;

        var isWritable = snapshot.IsReady && !isLocked && !isReadOnlyFlag;
        var isReadOnly = !isWritable;

        var supportsHardLinks = (meta.FileSystemFlags & Win32VolumeInterop.FileSupportsHardLinks) != 0 ||
                                string.Equals(fileSystem, "NTFS", StringComparison.OrdinalIgnoreCase);

        var hasRecycleBin = isWritable &&
                            kind is DriveKind.Internal or DriveKind.External &&
                            (snapshot.HasRecycleBinFolderOnDisk ||
                             string.Equals(fileSystem, "NTFS", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(fileSystem, "ReFS", StringComparison.OrdinalIgnoreCase));

        var volumeId = !string.IsNullOrWhiteSpace(meta.SerialNumberHex) && meta.SerialNumberHex != "0000-0000"
            ? meta.SerialNumberHex
            : $"VOL-{snapshot.RootPath.TrimEnd('\\', ':')}";

        return new DriveDescriptor
        {
            VolumeId = volumeId,
            Label = label,
            RootPath = snapshot.RootPath,
            FileSystem = fileSystem,
            TotalBytes = snapshot.IsReady ? Math.Max(0L, snapshot.TotalBytes) : 0L,
            FreeBytes = snapshot.IsReady ? Math.Max(0L, snapshot.FreeBytes) : 0L,
            Kind = kind,
            IsWritable = isWritable,
            IsReadOnly = isReadOnly,
            IsLocked = isLocked,
            HasRecycleBin = hasRecycleBin,
            SupportsHardLinks = supportsHardLinks
        };
    }

    private static DriveKind DetermineDriveKind(
        DriveType driveType,
        string rootPath,
        string fileSystem,
        bool hasRecycleBinFolderOnDisk)
    {
        return driveType switch
        {
            DriveType.Removable => DriveKind.Removable,
            DriveType.Network => DriveKind.Network,
            DriveType.CDRom => DriveKind.Optical,
            DriveType.Fixed => IsLikelyExternalFixedDrive(rootPath, fileSystem, hasRecycleBinFolderOnDisk)
                ? DriveKind.External
                : DriveKind.Internal,
            _ => DriveKind.Internal
        };
    }

    private static bool IsLikelyExternalFixedDrive(
        string rootPath,
        string fileSystem,
        bool hasRecycleBinFolderOnDisk)
    {
        var systemDrive = Environment.GetEnvironmentVariable("SystemDrive") ?? "C:";
        if (rootPath.StartsWith(systemDrive, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // Fixed drives formatted with exFAT or FAT32 (or lacking a system Recycle Bin on non-system letters)
        // are typically external USB HDDs/SSDs that report DriveType.Fixed.
        if (string.Equals(fileSystem, "exFAT", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(fileSystem, "FAT32", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return !hasRecycleBinFolderOnDisk &&
               !string.Equals(fileSystem, "NTFS", StringComparison.OrdinalIgnoreCase) &&
               !string.Equals(fileSystem, "ReFS", StringComparison.OrdinalIgnoreCase);
    }
}

