using System.Globalization;
using SimpleDisk.Core.Categorization;
using SimpleDisk.Core.Enums;
using SimpleDisk.Core.Indexing;

namespace SimpleDisk.Core.Analysis;

/// <summary>
/// Configuration parameters controlling squarified treemap layout granularity.
/// </summary>
public sealed record TreemapOptions(
    int MaxTiles = 180,
    double MinTileAreaPx = 120.0,
    double PaddingPx = 2.0);

/// <summary>
/// Represents a single laid-out rectangle inside a squarified treemap viewport.
/// </summary>
public sealed record TreemapTile(
    string FullPath,
    string DisplayName,
    long SizeBytes,
    double PercentageOfRoot,
    bool IsFolder,
    bool IsAggregatedOther,
    long ItemCount,
    FileCategory Category,
    double X,
    double Y,
    double Width,
    double Height);

/// <summary>
/// Pure, deterministic Bruls-Huizing-van Wijk squarified treemap layout engine.
/// Operates directly on <see cref="FolderNode"/> with zero UI framework dependencies.
/// </summary>
public static class SquarifiedTreemapLayout
{
    private readonly record struct LayoutItem(
        string FullPath,
        string DisplayName,
        long SizeBytes,
        bool IsFolder,
        bool IsAggregatedOther,
        long ItemCount,
        FileCategory Category);

    public static IReadOnlyList<TreemapTile> BuildLayout(
        FolderNode root,
        ExtensionTable extensions,
        double viewportWidth,
        double viewportHeight,
        TreemapOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(extensions);

        if (root.TotalBytes <= 0 || viewportWidth <= 4.0 || viewportHeight <= 4.0 ||
            double.IsNaN(viewportWidth) || double.IsNaN(viewportHeight) ||
            double.IsInfinity(viewportWidth) || double.IsInfinity(viewportHeight))
        {
            return [];
        }

        var opt = options ?? new TreemapOptions();
        var maxTiles = Math.Max(2, opt.MaxTiles);
        var minArea = Math.Max(0.0, opt.MinTileAreaPx);
        var padding = Math.Clamp(opt.PaddingPx, 0.0, 8.0);

        var extCategoryLookup = FileCategoryMap.BuildExtensionIdLookup(extensions);
        var rawItems = CollectChildren(root, extCategoryLookup);
        if (rawItems.Count == 0)
        {
            return [];
        }

        rawItems.Sort(static (a, b) =>
        {
            var cmp = b.SizeBytes.CompareTo(a.SizeBytes);
            return cmp != 0 ? cmp : StringComparer.OrdinalIgnoreCase.Compare(a.DisplayName, b.DisplayName);
        });

        long totalBytes = 0;
        for (var i = 0; i < rawItems.Count; i++)
        {
            totalBytes += rawItems[i].SizeBytes;
        }

        if (totalBytes <= 0)
        {
            return [];
        }

        var totalArea = viewportWidth * viewportHeight;
        var items = AggregateSmallTail(rawItems, totalBytes, totalArea, maxTiles, minArea, root.FullPath);

        var results = new List<TreemapTile>(items.Count);
        Squarify(items, totalBytes, root.TotalBytes, viewportWidth, viewportHeight, padding, results);
        return results;
    }

    private static List<LayoutItem> CollectChildren(FolderNode root, FileCategory[] extCategoryLookup)
    {
        var list = new List<LayoutItem>(root.Subfolders.Count + root.Files.Count);

        var subfolders = root.Subfolders;
        for (var i = 0; i < subfolders.Count; i++)
        {
            var sub = subfolders[i];
            if (sub.TotalBytes <= 0)
            {
                continue;
            }

            list.Add(new LayoutItem(
                FullPath: sub.FullPath,
                DisplayName: sub.Name,
                SizeBytes: sub.TotalBytes,
                IsFolder: true,
                IsAggregatedOther: false,
                ItemCount: sub.TotalFileCount,
                Category: InferDominantCategory(sub, extCategoryLookup)));
        }

        var files = root.Files;
        for (var i = 0; i < files.Count; i++)
        {
            var file = files[i];
            if (file.SizeBytes <= 0)
            {
                continue;
            }

            var category = file.ExtensionId < extCategoryLookup.Length
                ? extCategoryLookup[file.ExtensionId]
                : FileCategory.SystemOther;

            list.Add(new LayoutItem(
                FullPath: CombinePath(root.FullPath, file.Name),
                DisplayName: file.Name,
                SizeBytes: file.SizeBytes,
                IsFolder: false,
                IsAggregatedOther: false,
                ItemCount: 1,
                Category: category));
        }

        return list;
    }

    private static List<LayoutItem> AggregateSmallTail(
        List<LayoutItem> sortedItems,
        long totalBytes,
        double totalArea,
        int maxTiles,
        double minArea,
        string rootPath)
    {
        var kept = new List<LayoutItem>(Math.Min(sortedItems.Count, maxTiles));
        long otherBytes = 0;
        long otherCount = 0;
        var otherItemCount = 0;

        for (var i = 0; i < sortedItems.Count; i++)
        {
            var item = sortedItems[i];
            var projectedArea = (double)item.SizeBytes / totalBytes * totalArea;
            var fitsCap = kept.Count < maxTiles - 1;
            var isLargeEnough = kept.Count == 0 || projectedArea >= minArea;

            if (fitsCap && isLargeEnough)
            {
                kept.Add(item);
            }
            else
            {
                otherBytes += item.SizeBytes;
                otherCount += Math.Max(1L, item.ItemCount);
                otherItemCount++;
            }
        }

        if (otherItemCount == 1 && kept.Count < maxTiles)
        {
            kept.Add(sortedItems[^1]);
        }
        else if (otherBytes > 0)
        {
            kept.Add(new LayoutItem(
                FullPath: rootPath,
                DisplayName: string.Create(CultureInfo.InvariantCulture, $"Other ({otherItemCount:N0} smaller items)"),
                SizeBytes: otherBytes,
                IsFolder: false,
                IsAggregatedOther: true,
                ItemCount: otherCount,
                Category: FileCategory.SystemOther));
        }

        return kept;
    }

    private static void Squarify(
        List<LayoutItem> items,
        long totalBytes,
        long rootTotalBytes,
        double viewportWidth,
        double viewportHeight,
        double padding,
        List<TreemapTile> output)
    {
        var rx = 0.0;
        var ry = 0.0;
        var rw = viewportWidth;
        var rh = viewportHeight;
        var totalArea = viewportWidth * viewportHeight;

        var row = new List<(LayoutItem Item, double Area)>();
        var rowArea = 0.0;
        var index = 0;

        while (index < items.Count)
        {
            var item = items[index];
            var area = (double)item.SizeBytes / totalBytes * totalArea;

            if (row.Count == 0)
            {
                row.Add((item, area));
                rowArea = area;
                index++;
                continue;
            }

            var shortSide = Math.Min(rw, rh);
            var currentWorst = ComputeWorstAspectRatio(row, rowArea, shortSide);
            var candidateWorst = ComputeWorstAspectRatioWithExtra(row, rowArea, area, shortSide);

            if (candidateWorst <= currentWorst)
            {
                row.Add((item, area));
                rowArea += area;
                index++;
            }
            else
            {
                LayoutRow(row, rowArea, rootTotalBytes, padding, ref rx, ref ry, ref rw, ref rh, output);
                row.Clear();
                rowArea = 0.0;
            }
        }

        if (row.Count > 0)
        {
            LayoutRow(row, rowArea, rootTotalBytes, padding, ref rx, ref ry, ref rw, ref rh, output);
        }
    }

    private static void LayoutRow(
        List<(LayoutItem Item, double Area)> row,
        double rowArea,
        long rootTotalBytes,
        double padding,
        ref double rx,
        ref double ry,
        ref double rw,
        ref double rh,
        List<TreemapTile> output)
    {
        if (rowArea <= 0 || rw <= 0 || rh <= 0)
        {
            return;
        }

        var verticalStrip = rw >= rh;
        if (verticalStrip)
        {
            var stripWidth = Math.Min(rw, rowArea / rh);
            var yCursor = ry;

            for (var i = 0; i < row.Count; i++)
            {
                var (item, area) = row[i];
                var remainingHeight = Math.Max(0.0, ry + rh - yCursor);
                var tileHeight = i == row.Count - 1
                    ? remainingHeight
                    : Math.Min(remainingHeight, stripWidth > 0 ? area / stripWidth : 0.0);

                EmitTile(item, rootTotalBytes, rx, yCursor, stripWidth, tileHeight, padding, output);
                yCursor += tileHeight;
            }

            rx += stripWidth;
            rw = Math.Max(0.0, rw - stripWidth);
        }
        else
        {
            var stripHeight = Math.Min(rh, rowArea / rw);
            var xCursor = rx;

            for (var i = 0; i < row.Count; i++)
            {
                var (item, area) = row[i];
                var remainingWidth = Math.Max(0.0, rx + rw - xCursor);
                var tileWidth = i == row.Count - 1
                    ? remainingWidth
                    : Math.Min(remainingWidth, stripHeight > 0 ? area / stripHeight : 0.0);

                EmitTile(item, rootTotalBytes, xCursor, ry, tileWidth, stripHeight, padding, output);
                xCursor += tileWidth;
            }

            ry += stripHeight;
            rh = Math.Max(0.0, rh - stripHeight);
        }
    }

    private static void EmitTile(
        LayoutItem item,
        long rootTotalBytes,
        double x,
        double y,
        double width,
        double height,
        double padding,
        List<TreemapTile> output)
    {
        if (width <= 0.5 || height <= 0.5)
        {
            return;
        }

        var inset = Math.Min(padding * 0.5, Math.Min(width, height) * 0.25);
        var finalX = x + inset;
        var finalY = y + inset;
        var finalWidth = Math.Max(1.0, width - inset * 2.0);
        var finalHeight = Math.Max(1.0, height - inset * 2.0);
        var pct = rootTotalBytes > 0
            ? Math.Clamp((double)item.SizeBytes / rootTotalBytes * 100.0, 0.0, 100.0)
            : 0.0;

        output.Add(new TreemapTile(
            FullPath: item.FullPath,
            DisplayName: item.DisplayName,
            SizeBytes: item.SizeBytes,
            PercentageOfRoot: pct,
            IsFolder: item.IsFolder,
            IsAggregatedOther: item.IsAggregatedOther,
            ItemCount: item.ItemCount,
            Category: item.Category,
            X: finalX,
            Y: finalY,
            Width: finalWidth,
            Height: finalHeight));
    }

    private static double ComputeWorstAspectRatio(List<(LayoutItem Item, double Area)> row, double sumArea, double shortSide)
    {
        if (row.Count == 0 || sumArea <= 0 || shortSide <= 0)
        {
            return double.PositiveInfinity;
        }

        var sideSq = shortSide * shortSide;
        var sumSq = sumArea * sumArea;
        var worst = 0.0;

        for (var i = 0; i < row.Count; i++)
        {
            var area = row[i].Area;
            if (area <= 0)
            {
                continue;
            }

            var ratio = Math.Max(sideSq * area / sumSq, sumSq / (sideSq * area));
            if (ratio > worst)
            {
                worst = ratio;
            }
        }

        return worst;
    }

    private static double ComputeWorstAspectRatioWithExtra(
        List<(LayoutItem Item, double Area)> row,
        double existingSum,
        double extraArea,
        double shortSide)
    {
        var sumArea = existingSum + extraArea;
        if (sumArea <= 0 || shortSide <= 0)
        {
            return double.PositiveInfinity;
        }

        var sideSq = shortSide * shortSide;
        var sumSq = sumArea * sumArea;
        var worst = 0.0;

        for (var i = 0; i < row.Count; i++)
        {
            var area = row[i].Area;
            if (area <= 0)
            {
                continue;
            }

            var ratio = Math.Max(sideSq * area / sumSq, sumSq / (sideSq * area));
            if (ratio > worst)
            {
                worst = ratio;
            }
        }

        if (extraArea > 0)
        {
            var extraRatio = Math.Max(sideSq * extraArea / sumSq, sumSq / (sideSq * extraArea));
            if (extraRatio > worst)
            {
                worst = extraRatio;
            }
        }

        return worst;
    }

    private static FileCategory InferDominantCategory(FolderNode folder, FileCategory[] extCategoryLookup)
    {
        // Fast bounded sample of direct files (and first-level children) to give folders meaningful visual color
        // without walking an entire multi-million-file subtree on every viewport resize.
        Span<long> bytesByCat = stackalloc long[10];
        var sampled = 0;

        SampleFiles(folder.Files, extCategoryLookup, bytesByCat, ref sampled, maxSamples: 64);

        if (sampled == 0)
        {
            var subs = folder.Subfolders;
            for (var i = 0; i < subs.Count && sampled < 64; i++)
            {
                SampleFiles(subs[i].Files, extCategoryLookup, bytesByCat, ref sampled, maxSamples: 64);
            }
        }

        var bestCategory = FileCategory.SystemOther;
        long bestBytes = 0;
        for (var c = 0; c < bytesByCat.Length; c++)
        {
            if (bytesByCat[c] > bestBytes)
            {
                bestBytes = bytesByCat[c];
                bestCategory = (FileCategory)c;
            }
        }

        return bestCategory;
    }

    private static void SampleFiles(
        IReadOnlyList<FileRecord> files,
        FileCategory[] extCategoryLookup,
        Span<long> bytesByCat,
        ref int sampled,
        int maxSamples)
    {
        for (var i = 0; i < files.Count && sampled < maxSamples; i++)
        {
            var file = files[i];
            if (file.SizeBytes <= 0)
            {
                continue;
            }

            var cat = file.ExtensionId < extCategoryLookup.Length
                ? (int)extCategoryLookup[file.ExtensionId]
                : (int)FileCategory.SystemOther;

            if ((uint)cat < (uint)bytesByCat.Length)
            {
                bytesByCat[cat] += file.SizeBytes;
                sampled++;
            }
        }
    }

    private static string CombinePath(string folderPath, string fileName)
    {
        return folderPath.EndsWith('\\') || folderPath.EndsWith('/')
            ? folderPath + fileName
            : $"{folderPath}\\{fileName}";
    }
}
