using System.Runtime.InteropServices;

namespace SimpleDisk.Core.Indexing;

/// <summary>
/// Lightweight value-type record representing a scanned file in the in-memory index.
/// </summary>
[StructLayout(LayoutKind.Auto)]
public readonly record struct FileRecord(
    string Name,
    long SizeBytes,
    long LastModifiedTicks,
    long LastAccessedTicks,
    FileAttributes Attributes,
    ushort ExtensionId)
{
    private const FileAttributes RecallOnOpenAttribute = (FileAttributes)0x00040000;
    private const FileAttributes RecallOnDataAccessAttribute = (FileAttributes)0x00400000;
    private const FileAttributes UnpinnedAttribute = (FileAttributes)0x00100000;

    public DateTime LastModifiedUtc => new(LastModifiedTicks, DateTimeKind.Utc);

    public DateTime LastAccessedUtc => new(LastAccessedTicks, DateTimeKind.Utc);

    public bool IsCloudPlaceholder => IsCloudPlaceholderAttribute(Attributes);

    public bool IsReparsePoint => (Attributes & FileAttributes.ReparsePoint) != 0;

    public static bool IsCloudPlaceholderAttribute(FileAttributes attributes)
    {
        const FileAttributes cloudMask =
            FileAttributes.Offline |
            RecallOnOpenAttribute |
            RecallOnDataAccessAttribute |
            UnpinnedAttribute;

        return (attributes & cloudMask) != 0;
    }
}

