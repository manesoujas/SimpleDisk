using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using SimpleDisk.Core.Formatting;
using SimpleDisk.Core.Indexing;

namespace SimpleDisk.Presentation.ViewModels;

/// <summary>
/// Represents a single breadcrumb segment in the Folder Explorer navigation bar.
/// </summary>
public sealed record BreadcrumbSegmentViewModel(string Name, FolderTreeItemViewModel TargetNode);

/// <summary>
/// Lazily-populated ViewModel for a <see cref="FolderNode"/> in the virtualized Folder Explorer tree.
/// Child folders are instantiated only when the user expands a node, keeping 1M+ file indexes smooth.
/// </summary>
public sealed partial class FolderTreeItemViewModel : ObservableObject
{
    private readonly FolderNode? _node;
    private bool _childrenLoaded;

    [ObservableProperty]
    private bool _isExpanded;

    [ObservableProperty]
    private bool _isSelected;

    public FolderTreeItemViewModel(FolderNode node, FolderTreeItemViewModel? parent = null)
    {
        _node = node ?? throw new ArgumentNullException(nameof(node));
        Parent = parent;
        Name = node.Name;
        FullPath = node.FullPath;
        TotalBytes = node.TotalBytes;
        FormattedSize = ByteSizeFormatter.Format(node.TotalBytes);
        FileCountText = $"{node.TotalFileCount:N0} files";

        var parentBytes = node.Parent?.TotalBytes ?? node.TotalBytes;
        PercentageOfParent = parentBytes > 0
            ? Math.Clamp((double)node.TotalBytes / parentBytes * 100.0, 0.0, 100.0)
            : 100.0;
        PercentageText = $"{PercentageOfParent:F1}%";

        Children = [];
        if (node.Subfolders.Count > 0)
        {
            // Sentinel dummy item so the TreeView expander arrow is visible before expansion
            Children.Add(new FolderTreeItemViewModel());
        }
    }

    private FolderTreeItemViewModel()
    {
        IsPlaceholder = true;
        Name = "Loading...";
        FullPath = string.Empty;
        FormattedSize = string.Empty;
        FileCountText = string.Empty;
        PercentageText = string.Empty;
        Children = [];
    }

    public bool IsPlaceholder { get; }

    public FolderNode? BackingNode => _node;

    public FolderTreeItemViewModel? Parent { get; }

    public string Name { get; }

    public string FullPath { get; }

    public long TotalBytes { get; }

    public string FormattedSize { get; }

    public string FileCountText { get; }

    public double PercentageOfParent { get; }

    public string PercentageText { get; }

    public ObservableCollection<FolderTreeItemViewModel> Children { get; }

    partial void OnIsExpandedChanged(bool value)
    {
        if (value)
        {
            EnsureChildrenLoaded();
        }
    }

    public void EnsureChildrenLoaded()
    {
        if (_childrenLoaded || _node is null)
        {
            return;
        }

        _childrenLoaded = true;
        Children.Clear();

        var sortedChildren = _node.Subfolders
            .OrderByDescending(f => f.TotalBytes)
            .ToList();

        foreach (var child in sortedChildren)
        {
            Children.Add(new FolderTreeItemViewModel(child, this));
        }
    }
}

