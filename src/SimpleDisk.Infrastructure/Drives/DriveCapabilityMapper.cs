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

        var busKind = DetermineBusKind(snapshot.DriveType, meta.BusKind);
        var kind = DetermineDriveKind(
            snapshot.DriveType,
            snapshot.RootPath,
            fileSystem,
            snapshot.HasRecycleBinFolderOnDisk,
            busKind);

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

        var legacySerial = !string.IsNullOrWhiteSpace(meta.SerialNumberHex) && meta.SerialNumberHex != "0000-0000"
            ? meta.SerialNumberHex
            : null;

        var volumeId = !string.IsNullOrWhiteSpace(meta.VolumeGuidId)
            ? meta.VolumeGuidId
            : (legacySerial ?? $"VOL-{snapshot.RootPath.TrimEnd('\\', ':')}");

        return new DriveDescriptor
        {
            VolumeId = volumeId,
            LegacySerialVolumeId = legacySerial,
            Label = label,
            RootPath = snapshot.RootPath,
            FileSystem = fileSystem,
            TotalBytes = snapshot.IsReady ? Math.Max(0L, snapshot.TotalBytes) : 0L,
            FreeBytes = snapshot.IsReady ? Math.Max(0L, snapshot.FreeBytes) : 0L,
            Kind = kind,
            BusKind = busKind,
            IsWritable = isWritable,
            IsReadOnly = isReadOnly,
            IsLocked = isLocked,
            HasRecycleBin = hasRecycleBin,
            SupportsHardLinks = supportsHardLinks
        };
    }

    private static StorageBusKind DetermineBusKind(DriveType driveType, StorageBusKind reportedBusKind)
    {
        if (reportedBusKind != StorageBusKind.Unknown)
        {
            return reportedBusKind;
        }

        return driveType switch
        {
            DriveType.Network => StorageBusKind.Network,
            DriveType.CDRom => StorageBusKind.Optical,
            _ => StorageBusKind.Unknown
        };
    }

    private static DriveKind DetermineDriveKind(
        DriveType driveType,
        string rootPath,
        string fileSystem,
        bool hasRecycleBinFolderOnDisk,
        StorageBusKind busKind)
    {
        return driveType switch
        {
            DriveType.Removable => DriveKind.Removable,
            DriveType.Network => DriveKind.Network,
            DriveType.CDRom => DriveKind.Optical,
            DriveType.Fixed => ClassifyFixedDrive(rootPath, fileSystem, hasRecycleBinFolderOnDisk, busKind),
            _ => DriveKind.Internal
        };
    }

    private static DriveKind ClassifyFixedDrive(
        string rootPath,
        string fileSystem,
        bool hasRecycleBinFolderOnDisk,
        StorageBusKind busKind)
    {
        var systemDrive = Environment.GetEnvironmentVariable("SystemDrive") ?? "C:";
        if (rootPath.StartsWith(systemDrive, StringComparison.OrdinalIgnoreCase))
        {
            return DriveKind.Internal;
        }

        // Prefer authoritative Win32 IOCTL_STORAGE_QUERY_PROPERTY bus classification over heuristics.
        if (busKind is StorageBusKind.Usb or StorageBusKind.Sd)
        {
            return DriveKind.External;
        }

        if (busKind is StorageBusKind.Nvme or StorageBusKind.Sata or StorageBusKind.Raid or StorageBusKind.Scsi)
        {
            return DriveKind.Internal;
        }

        // Fallback heuristic when IOCTL bus type is unavailable (e.g., virtualized/restricted hosts).
        if (string.Equals(fileSystem, "exFAT", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(fileSystem, "FAT32", StringComparison.OrdinalIgnoreCase))
        {
            return DriveKind.External;
        }

        return !hasRecycleBinFolderOnDisk &&
               !string.Equals(fileSystem, "NTFS", StringComparison.OrdinalIgnoreCase) &&
               !string.Equals(fileSystem, "ReFS", StringComparison.OrdinalIgnoreCase)
            ? DriveKind.External
            : DriveKind.Internal;
    }
}
