using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using SimpleDisk.Core.Enums;

namespace SimpleDisk.Infrastructure.Drives;

/// <summary>
/// P/Invoke interop for Win32 volume metadata, Volume GUID identity, and storage bus detection.
/// Runs strictly under standard user privileges (<c>asInvoker</c>).
/// </summary>
public static partial class Win32VolumeInterop
{
    public const uint FileSupportsHardLinks = 0x00400000;
    public const uint FileReadOnlyVolume = 0x00080000;
    public const int ErrorFveLockedVolume = unchecked((int)0x80310000);

    private const uint IoctlStorageQueryProperty = 0x002D1400;
    private const uint FileShareReadWriteDelete = 0x00000001 | 0x00000002 | 0x00000004;
    private const uint OpenExisting = 3;
    private const int StorageDeviceDescriptorMinHeaderBytes = 32;
    private const int RemovableMediaOffset = 10;
    private const int BusTypeOffset = 28;

    public sealed record VolumeMetadata(
        string SerialNumberHex,
        string VolumeName,
        string FileSystemName,
        uint FileSystemFlags,
        int LastWin32Error,
        bool Succeeded,
        string? VolumeGuidId = null,
        StorageBusKind BusKind = StorageBusKind.Unknown,
        bool? IsRemovableMedia = null);

    public static VolumeMetadata ProbeVolume(string rootPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);

        if (!OperatingSystem.IsWindows())
        {
            return new VolumeMetadata("0000-0000", string.Empty, "UNKNOWN", 0, 0, false);
        }

        var normalizedMountPoint = rootPath.EndsWith('\\') ? rootPath : $"{rootPath}\\";
        var volumeGuidId = TryQueryVolumeGuidId(normalizedMountPoint);
        var (busKind, isRemovableMedia) = TryQueryStorageBusProperty(normalizedMountPoint);

        const int bufferCapacity = 261;
        Span<char> volumeNameBuffer = stackalloc char[bufferCapacity];
        Span<char> fileSystemBuffer = stackalloc char[bufferCapacity];

        var succeeded = GetVolumeInformationW(
            normalizedMountPoint,
            volumeNameBuffer,
            bufferCapacity,
            out var serialNumber,
            out _,
            out var flags,
            fileSystemBuffer,
            bufferCapacity);

        var lastError = succeeded ? 0 : Marshal.GetLastPInvokeError();

        if (!succeeded)
        {
            return new VolumeMetadata(
                SerialNumberHex: "0000-0000",
                VolumeName: string.Empty,
                FileSystemName: string.Empty,
                FileSystemFlags: 0,
                LastWin32Error: lastError,
                Succeeded: false,
                VolumeGuidId: volumeGuidId,
                BusKind: busKind,
                IsRemovableMedia: isRemovableMedia);
        }

        var high = (ushort)(serialNumber >> 16);
        var low = (ushort)(serialNumber & 0xFFFF);
        var formattedSerial = string.Create(
            CultureInfo.InvariantCulture,
            $"{high:X4}-{low:X4}");

        var volumeName = ExtractNullTerminatedString(volumeNameBuffer);
        var fileSystemName = ExtractNullTerminatedString(fileSystemBuffer);

        return new VolumeMetadata(
            SerialNumberHex: formattedSerial,
            VolumeName: volumeName,
            FileSystemName: fileSystemName,
            FileSystemFlags: flags,
            LastWin32Error: 0,
            Succeeded: true,
            VolumeGuidId: volumeGuidId,
            BusKind: busKind,
            IsRemovableMedia: isRemovableMedia);
    }

    /// <summary>
    /// Formats a Win32 volume mount name (e.g. <c>\\?\Volume{GUID}\</c>) into a compact stable VolumeId.
    /// </summary>
    internal static string? FormatVolumeGuidId(string? rawVolumeName)
    {
        if (string.IsNullOrWhiteSpace(rawVolumeName))
        {
            return null;
        }

        var openBrace = rawVolumeName.IndexOf('{');
        var closeBrace = rawVolumeName.IndexOf('}');
        if (openBrace < 0 || closeBrace <= openBrace + 1)
        {
            return null;
        }

        var guidText = rawVolumeName.Substring(openBrace + 1, closeBrace - openBrace - 1);
        return Guid.TryParse(guidText, out var parsed)
            ? $"GUID:{parsed.ToString("D", CultureInfo.InvariantCulture).ToUpperInvariant()}"
            : null;
    }

    /// <summary>
    /// Maps a Win32 <c>STORAGE_BUS_TYPE</c> integer value to <see cref="StorageBusKind"/>.
    /// </summary>
    internal static StorageBusKind MapWin32BusType(uint win32BusType)
    {
        return win32BusType switch
        {
            1 => StorageBusKind.Scsi,      // BusTypeScsi
            2 => StorageBusKind.Optical,   // BusTypeAtapi
            3 => StorageBusKind.Sata,      // BusTypeAta
            4 => StorageBusKind.Usb,       // BusType1394 (external IEEE 1394)
            5 => StorageBusKind.Scsi,      // BusTypeSsa
            6 => StorageBusKind.Scsi,      // BusTypeFibre
            7 => StorageBusKind.Usb,       // BusTypeUsb
            8 => StorageBusKind.Raid,      // BusTypeRAID
            9 => StorageBusKind.Scsi,      // BusTypeiScsi
            10 => StorageBusKind.Scsi,     // BusTypeSas
            11 => StorageBusKind.Sata,     // BusTypeSata
            12 => StorageBusKind.Sd,       // BusTypeSd
            13 => StorageBusKind.Sd,       // BusTypeMmc
            14 => StorageBusKind.Virtual,  // BusTypeVirtual
            15 => StorageBusKind.Virtual,  // BusTypeFileBackedVirtual
            16 => StorageBusKind.Virtual,  // BusTypeSpaces
            17 => StorageBusKind.Nvme,     // BusTypeNvme
            18 => StorageBusKind.Nvme,     // BusTypeSCM
            19 => StorageBusKind.Sd,       // BusTypeUfs
            20 => StorageBusKind.Network,  // BusTypeNvmeof
            _ => StorageBusKind.Unknown
        };
    }

    private static string? TryQueryVolumeGuidId(string normalizedMountPoint)
    {
        Span<char> volumeGuidBuffer = stackalloc char[128];
        if (!GetVolumeNameForVolumeMountPointW(normalizedMountPoint, volumeGuidBuffer, (uint)volumeGuidBuffer.Length))
        {
            return null;
        }

        var raw = ExtractNullTerminatedString(volumeGuidBuffer);
        return FormatVolumeGuidId(raw);
    }

    private static (StorageBusKind BusKind, bool? IsRemovableMedia) TryQueryStorageBusProperty(string normalizedMountPoint)
    {
        // Only query device path for standard drive-letter roots (e.g. "C:\")
        if (normalizedMountPoint.Length < 2 || !char.IsAsciiLetter(normalizedMountPoint[0]) || normalizedMountPoint[1] != ':')
        {
            return (StorageBusKind.Unknown, null);
        }

        var devicePath = $@"\\.\{char.ToUpperInvariant(normalizedMountPoint[0])}:";

        // dwDesiredAccess = 0 queries metadata only and does not require Administrator privileges.
        using var handle = CreateFileW(
            devicePath,
            dwDesiredAccess: 0,
            dwShareMode: FileShareReadWriteDelete,
            lpSecurityAttributes: nint.Zero,
            dwCreationDisposition: OpenExisting,
            dwFlagsAndAttributes: 0,
            hTemplateFile: nint.Zero);

        if (handle.IsInvalid)
        {
            return (StorageBusKind.Unknown, null);
        }

        // STORAGE_PROPERTY_QUERY: PropertyId = StorageDeviceProperty (0), QueryType = PropertyStandardQuery (0)
        Span<byte> queryBuffer = stackalloc byte[12];
        queryBuffer.Clear();

        Span<byte> descriptorBuffer = stackalloc byte[512];
        descriptorBuffer.Clear();

        var ok = DeviceIoControl(
            handle,
            IoctlStorageQueryProperty,
            queryBuffer,
            (uint)queryBuffer.Length,
            descriptorBuffer,
            (uint)descriptorBuffer.Length,
            out var bytesReturned,
            nint.Zero);

        if (!ok || bytesReturned < StorageDeviceDescriptorMinHeaderBytes)
        {
            return (StorageBusKind.Unknown, null);
        }

        var removableMedia = descriptorBuffer[RemovableMediaOffset] != 0;
        var rawBusType = BinaryPrimitives.ReadUInt32LittleEndian(descriptorBuffer.Slice(BusTypeOffset, 4));
        return (MapWin32BusType(rawBusType), removableMedia);
    }

    private static string ExtractNullTerminatedString(ReadOnlySpan<char> buffer)
    {
        var nullIndex = buffer.IndexOf('\0');
        return nullIndex <= 0
            ? string.Empty
            : buffer[..nullIndex].ToString();
    }

    [LibraryImport("kernel32.dll", EntryPoint = "GetVolumeInformationW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetVolumeInformationW(
        string lpRootPathName,
        Span<char> lpVolumeNameBuffer,
        int nVolumeNameSize,
        out uint lpVolumeSerialNumber,
        out uint lpMaximumComponentLength,
        out uint lpFileSystemFlags,
        Span<char> lpFileSystemNameBuffer,
        int nFileSystemNameSize);

    [LibraryImport("kernel32.dll", EntryPoint = "GetVolumeNameForVolumeMountPointW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetVolumeNameForVolumeMountPointW(
        string lpszVolumeMountPoint,
        Span<char> lpszVolumeName,
        uint cchBufferLength);

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFileW(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        nint lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        nint hTemplateFile);

    [LibraryImport("kernel32.dll", EntryPoint = "DeviceIoControl", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeviceIoControl(
        SafeFileHandle hDevice,
        uint dwIoControlCode,
        ReadOnlySpan<byte> lpInBuffer,
        uint nInBufferSize,
        Span<byte> lpOutBuffer,
        uint nOutBufferSize,
        out uint lpBytesReturned,
        nint lpOverlapped);
}
