using System.Collections.Concurrent;

namespace SimpleDisk.Core.Indexing;

/// <summary>
/// Thread-safe intern table mapping normalized lowercase file extensions to compact 16-bit IDs.
/// </summary>
public sealed class ExtensionTable
{
    public const ushort EmptyExtensionId = 0;

    private readonly ConcurrentDictionary<string, ushort> _extensionToId = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _idToExtension = [string.Empty];
    private readonly object _syncLock = new();

    public ExtensionTable()
    {
        _extensionToId[string.Empty] = EmptyExtensionId;
    }

    public int Count
    {
        get
        {
            lock (_syncLock)
            {
                return _idToExtension.Count;
            }
        }
    }

    public ushort GetOrAddId(ReadOnlySpan<char> fileName)
    {
        var extSpan = ExtractExtensionSpan(fileName);
        if (extSpan.IsEmpty)
        {
            return EmptyExtensionId;
        }

        var normalized = extSpan.ToString().ToLowerInvariant();
        if (_extensionToId.TryGetValue(normalized, out var existingId))
        {
            return existingId;
        }

        lock (_syncLock)
        {
            if (_extensionToId.TryGetValue(normalized, out existingId))
            {
                return existingId;
            }

            if (_idToExtension.Count >= ushort.MaxValue)
            {
                return EmptyExtensionId;
            }

            var newId = (ushort)_idToExtension.Count;
            _idToExtension.Add(normalized);
            _extensionToId[normalized] = newId;
            return newId;
        }
    }

    public string GetExtension(ushort extensionId)
    {
        lock (_syncLock)
        {
            return extensionId < _idToExtension.Count
                ? _idToExtension[extensionId]
                : string.Empty;
        }
    }

    private static ReadOnlySpan<char> ExtractExtensionSpan(ReadOnlySpan<char> fileName)
    {
        var lastDot = fileName.LastIndexOf('.');
        if (lastDot <= 0 || lastDot == fileName.Length - 1)
        {
            return ReadOnlySpan<char>.Empty;
        }

        return fileName[lastDot..];
    }
}

