using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace SimpleDisk.Infrastructure.Duplicates;

/// <summary>
/// Queries NTFS/ReFS file index and hard-link count via Win32 <c>GetFileInformationByHandle</c>.
/// </summary>
public static partial class Win32HardLinkDetector
{
    private const uint FileReadAttributes = 0x0080;
    private const uint FileShareReadWriteDelete = 0x00000001 | 0x00000002 | 0x00000004;
    private const uint OpenExisting = 3;
    private const uint FileFlagBackupSemantics = 0x02000000;

    [StructLayout(LayoutKind.Sequential)]
    private struct ByHandleFileInformation
    {
        public uint FileAttributes;
        public uint CreationTimeLow;
        public uint CreationTimeHigh;
        public uint LastAccessTimeLow;
        public uint LastAccessTimeHigh;
        public uint LastWriteTimeLow;
        public uint LastWriteTimeHigh;
        public uint VolumeSerialNumber;
        public uint FileSizeHigh;
        public uint FileSizeLow;
        public uint NumberOfLinks;
        public uint FileIndexHigh;
        public uint FileIndexLow;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFileW(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [LibraryImport("kernel32.dll", EntryPoint = "GetFileInformationByHandle", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFileInformationByHandle(
        SafeFileHandle hFile,
        out ByHandleFileInformation lpFileInformation);

    /// <summary>
    /// Attempts to read the 64-bit NTFS file ID and hard-link count for a file path.
    /// </summary>
    public static bool TryGetHardLinkInfo(string fullPath, out ulong fileId, out uint hardLinkCount)
    {
        fileId = 0;
        hardLinkCount = 1;

        if (string.IsNullOrWhiteSpace(fullPath))
        {
            return false;
        }

        try
        {
            using var handle = CreateFileW(
                fullPath,
                FileReadAttributes,
                FileShareReadWriteDelete,
                IntPtr.Zero,
                OpenExisting,
                FileFlagBackupSemantics,
                IntPtr.Zero);

            if (handle.IsInvalid)
            {
                return false;
            }

            if (!GetFileInformationByHandle(handle, out var info))
            {
                return false;
            }

            fileId = ((ulong)info.FileIndexHigh << 32) | info.FileIndexLow;
            hardLinkCount = info.NumberOfLinks == 0 ? 1 : info.NumberOfLinks;
            return true;
        }
        catch
        {
            return false;
        }
    }
}

