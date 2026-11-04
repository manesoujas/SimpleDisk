using System.Globalization;
using System.Runtime.InteropServices;

namespace SimpleDisk.Infrastructure.Drives;

/// <summary>
/// P/Invoke interop for Win32 volume metadata and capability flags.
/// </summary>
public static partial class Win32VolumeInterop
{
    public const uint FileSupportsHardLinks = 0x00400000;
    public const uint FileReadOnlyVolume = 0x00080000;
    public const int ErrorFveLockedVolume = unchecked((int)0x80310000);

    public sealed record VolumeMetadata(
        string SerialNumberHex,
        string VolumeName,
        string FileSystemName,
        uint FileSystemFlags,
        int LastWin32Error,
        bool Succeeded);

    public static VolumeMetadata ProbeVolume(string rootPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);

        if (!OperatingSystem.IsWindows())
        {
            return new VolumeMetadata("0000-0000", string.Empty, "UNKNOWN", 0, 0, false);
        }

        const int bufferCapacity = 261;
        Span<char> volumeNameBuffer = stackalloc char[bufferCapacity];
        Span<char> fileSystemBuffer = stackalloc char[bufferCapacity];

        var succeeded = GetVolumeInformationW(
            rootPath,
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
                Succeeded: false);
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
            Succeeded: true);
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
}

