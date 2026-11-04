using System.Collections.Frozen;
using SimpleDisk.Core.Enums;
using SimpleDisk.Core.Indexing;

namespace SimpleDisk.Core.Categorization;

/// <summary>
/// Centralized, table-driven mapping of file extensions to <see cref="FileCategory"/> values.
/// </summary>
public static class FileCategoryMap
{
    private static readonly FrozenDictionary<string, FileCategory> ExtensionMap = CreateExtensionMap();

    public static string GetDisplayName(FileCategory category) => category switch
    {
        FileCategory.Documents => "Documents",
        FileCategory.Images => "Images",
        FileCategory.Video => "Video",
        FileCategory.Audio => "Audio",
        FileCategory.Archives => "Archives",
        FileCategory.Installers => "Installers",
        FileCategory.CodeDev => "Code / Dev",
        FileCategory.DatabasesVirtualDisks => "Databases / Virtual Disks",
        _ => "System / Other"
    };

    public static FileCategory ClassifyExtension(string? extension)
    {
        if (string.IsNullOrWhiteSpace(extension))
        {
            return FileCategory.SystemOther;
        }

        var normalized = extension.StartsWith('.')
            ? extension
            : $".{extension}";

        return ExtensionMap.GetValueOrDefault(normalized, FileCategory.SystemOther);
    }

    public static FileCategory ClassifyFileName(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return FileCategory.SystemOther;
        }

        var ext = Path.GetExtension(fileName);
        return ClassifyExtension(ext);
    }

    /// <summary>
    /// Pre-computes an array mapping each <see cref="ExtensionTable"/> ID to its <see cref="FileCategory"/>
    /// for O(1) allocation-free classification during 1M+ file analysis passes.
    /// </summary>
    public static FileCategory[] BuildExtensionIdLookup(ExtensionTable extensionTable)
    {
        ArgumentNullException.ThrowIfNull(extensionTable);

        var count = extensionTable.Count;
        var lookup = new FileCategory[count];
        lookup[0] = FileCategory.SystemOther;

        for (ushort id = 1; id < count; id++)
        {
            var ext = extensionTable.GetExtension(id);
            lookup[id] = ClassifyExtension(ext);
        }

        return lookup;
    }

    private static FrozenDictionary<string, FileCategory> CreateExtensionMap()
    {
        var map = new Dictionary<string, FileCategory>(StringComparer.OrdinalIgnoreCase);

        static void Register(Dictionary<string, FileCategory> target, FileCategory category, ReadOnlySpan<string> extensions)
        {
            foreach (var ext in extensions)
            {
                target[ext] = category;
            }
        }

        Register(map, FileCategory.Documents,
        [
            ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".rtf",
            ".odt", ".ods", ".odp", ".csv", ".md", ".epub", ".mobi", ".pages", ".numbers", ".one"
        ]);

        Register(map, FileCategory.Images,
        [
            ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".svg", ".ico", ".tif", ".tiff",
            ".heic", ".heif", ".raw", ".cr2", ".nef", ".arw", ".dng", ".psd", ".ai", ".avif"
        ]);

        Register(map, FileCategory.Video,
        [
            ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".flv", ".webm", ".m4v", ".mpeg", ".mpg",
            ".3gp", ".ts", ".m2ts", ".vob", ".ogv"
        ]);

        Register(map, FileCategory.Audio,
        [
            ".mp3", ".wav", ".flac", ".aac", ".ogg", ".wma", ".m4a", ".opus", ".aiff", ".alac", ".mid", ".midi"
        ]);

        Register(map, FileCategory.Archives,
        [
            ".zip", ".rar", ".7z", ".tar", ".gz", ".tgz", ".bz2", ".xz", ".zst", ".cab", ".lz4"
        ]);

        Register(map, FileCategory.Installers,
        [
            ".msi", ".msix", ".msixbundle", ".appx", ".appxbundle", ".iso", ".img", ".dmg", ".pkg", ".deb", ".rpm", ".exe"
        ]);

        Register(map, FileCategory.CodeDev,
        [
            ".cs", ".vb", ".fs", ".cpp", ".c", ".h", ".hpp", ".rs", ".go", ".py", ".js", ".ts",
            ".jsx", ".tsx", ".java", ".kt", ".swift", ".rb", ".php", ".html", ".css", ".scss",
            ".json", ".xml", ".yaml", ".yml", ".toml", ".sln", ".csproj", ".props", ".targets",
            ".pdb", ".nupkg", ".jar", ".wasm", ".sh", ".ps1", ".cmd", ".bat"
        ]);

        Register(map, FileCategory.DatabasesVirtualDisks,
        [
            ".db", ".sqlite", ".sqlite3", ".mdf", ".ldf", ".ndf", ".bak", ".accdb", ".mdb",
            ".vhd", ".vhdx", ".vmdk", ".vdi", ".qcow2", ".ova", ".ovf", ".ost", ".pst"
        ]);

        return map.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }
}

