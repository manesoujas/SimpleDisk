namespace SimpleDisk.Core.Indexing;

/// <summary>
/// Represents a folder node in the in-memory scan index with bottom-up size and count aggregation.
/// </summary>
public sealed class FolderNode
{
    private readonly List<FolderNode> _subfolders = [];
    private readonly List<FileRecord> _files = [];
    private readonly object _subfolderLock = new();

    public FolderNode(string name, string fullPath, FolderNode? parent = null, long lastModifiedTicks = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);

        Name = name;
        FullPath = fullPath;
        Parent = parent;
        LastModifiedTicks = lastModifiedTicks;
    }

    public string Name { get; }

    public string FullPath { get; }

    public FolderNode? Parent { get; }

    public long LastModifiedTicks { get; set; }

    public IReadOnlyList<FolderNode> Subfolders => _subfolders;

    public IReadOnlyList<FileRecord> Files => _files;

    /// <summary>
    /// Total bytes of files directly inside this folder (excluding subfolders).
    /// </summary>
    public long OwnFilesBytes { get; private set; }

    /// <summary>
    /// Total bytes in this folder and all descendant subfolders, aggregated bottom-up.
    /// </summary>
    public long TotalBytes { get; private set; }

    /// <summary>
    /// Total number of files in this folder and all descendant subfolders.
    /// </summary>
    public long TotalFileCount { get; private set; }

    /// <summary>
    /// Total number of descendant subfolders under this folder.
    /// </summary>
    public int TotalFolderCount { get; private set; }

    public void AddSubfolder(FolderNode subfolder)
    {
        ArgumentNullException.ThrowIfNull(subfolder);
        lock (_subfolderLock)
        {
            _subfolders.Add(subfolder);
        }
    }

    public void AddFile(in FileRecord file)
    {
        _files.Add(file);
    }

    /// <summary>
    /// Iteratively computes <see cref="OwnFilesBytes"/>, <see cref="TotalBytes"/>, <see cref="TotalFileCount"/>,
    /// and <see cref="TotalFolderCount"/> from the leaves up to this root node without recursion.
    /// </summary>
    public void RecalculateAggregatesBottomUp()
    {
        var traversalStack = new Stack<FolderNode>();
        var postOrder = new Stack<FolderNode>();

        traversalStack.Push(this);
        while (traversalStack.Count > 0)
        {
            var current = traversalStack.Pop();
            postOrder.Push(current);

            var children = current._subfolders;
            for (var i = 0; i < children.Count; i++)
            {
                traversalStack.Push(children[i]);
            }
        }

        while (postOrder.Count > 0)
        {
            var node = postOrder.Pop();
            node._files.TrimExcess();
            node._subfolders.TrimExcess();

            long ownBytes = 0;
            var files = node._files;
            for (var i = 0; i < files.Count; i++)
            {
                ownBytes += files[i].SizeBytes;
            }

            long totalBytes = ownBytes;
            long totalFiles = files.Count;
            var totalFolders = node._subfolders.Count;

            var subfolders = node._subfolders;
            for (var i = 0; i < subfolders.Count; i++)
            {
                var child = subfolders[i];
                totalBytes += child.TotalBytes;
                totalFiles += child.TotalFileCount;
                totalFolders += child.TotalFolderCount;
            }

            node.OwnFilesBytes = ownBytes;
            node.TotalBytes = totalBytes;
            node.TotalFileCount = totalFiles;
            node.TotalFolderCount = totalFolders;
        }
    }
}

