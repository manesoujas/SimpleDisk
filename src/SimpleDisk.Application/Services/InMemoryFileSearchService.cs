using System.Diagnostics;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Core.Analysis;
using SimpleDisk.Core.Categorization;
using SimpleDisk.Core.Enums;
using SimpleDisk.Core.Indexing;
using SimpleDisk.Core.Models;
using SimpleDisk.Core.Policies;

namespace SimpleDisk.Application.Services;

/// <summary>
/// Zero-I/O, bounded-memory file search engine over the in-memory <see cref="FolderNode"/> scan index.
/// Uses an iterative DFS traversal and a bounded priority queue so broad queries never spike RAM.
/// </summary>
public sealed class InMemoryFileSearchService : IFileSearchService
{
    private readonly IProtectedPathPolicy _protectedPathPolicy;

    public InMemoryFileSearchService(IProtectedPathPolicy protectedPathPolicy)
    {
        _protectedPathPolicy = protectedPathPolicy ?? throw new ArgumentNullException(nameof(protectedPathPolicy));
    }

    public Task<FileSearchResult> SearchAsync(
        ScanSession session,
        string rawQuery,
        FileSearchSortOrder sortOrder = FileSearchSortOrder.SizeDescending,
        int maxResults = 500,
        DateTimeOffset? referenceTimeUtc = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        var cap = Math.Clamp(maxResults, 1, 5000);
        var query = FileSearchQuery.Parse(rawQuery);
        var nowUtc = (referenceTimeUtc ?? DateTimeOffset.UtcNow).UtcDateTime;

        if (query.IsEmpty)
        {
            return Task.FromResult(new FileSearchResult(
                Query: query.RawQuery,
                Matches: [],
                TotalMatchedCount: 0,
                TotalMatchedBytes: 0,
                Duration: TimeSpan.Zero,
                IsTruncated: false));
        }

        return Task.Run(() => ExecuteSearch(session, query, sortOrder, cap, nowUtc, cancellationToken), cancellationToken);
    }

    private FileSearchResult ExecuteSearch(
        ScanSession session,
        FileSearchQuery query,
        FileSearchSortOrder sortOrder,
        int maxResults,
        DateTime referenceTimeUtc,
        CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        var extTable = session.Extensions;
        var extCategoryLookup = FileCategoryMap.BuildExtensionIdLookup(extTable);

        // Cache extension strings once by ushort ExtensionId to avoid repeated lookups on the hot loop
        var extCount = extTable.Count;
        var extStrings = new string[extCount];
        for (var i = 0; i < extCount; i++)
        {
            extStrings[i] = extTable.GetExtension((ushort)i);
        }

        // Min-heap holds the "worst" item among the current top-K at the root so eviction is O(log K).
        var heap = new PriorityQueue<CandidateMatch, CandidateMatch>(maxResults + 1, CreateEvictionComparer(sortOrder));

        long totalMatchedCount = 0;
        long totalMatchedBytes = 0;
        var foldersVisited = 0;

        var stack = new Stack<FolderNode>();
        stack.Push(session.RootNode);

        while (stack.Count > 0)
        {
            if ((++foldersVisited & 0xFF) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var folder = stack.Pop();
            var subfolders = folder.Subfolders;
            for (var i = subfolders.Count - 1; i >= 0; i--)
            {
                stack.Push(subfolders[i]);
            }

            var files = folder.Files;
            var folderPath = folder.FullPath;

            for (var i = 0; i < files.Count; i++)
            {
                var file = files[i];
                var ext = file.ExtensionId < extStrings.Length ? extStrings[file.ExtensionId] : string.Empty;
                var category = file.ExtensionId < extCategoryLookup.Length
                    ? extCategoryLookup[file.ExtensionId]
                    : FileCategory.SystemOther;
                var modifiedUtc = file.LastModifiedTicks > 0
                    ? new DateTime(file.LastModifiedTicks, DateTimeKind.Utc)
                    : DateTime.UnixEpoch;

                if (!query.Matches(file.Name, folderPath, ext, file.SizeBytes, category, modifiedUtc, referenceTimeUtc))
                {
                    continue;
                }

                totalMatchedCount++;
                totalMatchedBytes += file.SizeBytes;

                var candidate = new CandidateMatch(
                    FileName: file.Name,
                    FolderPath: folderPath,
                    Extension: ext,
                    SizeBytes: file.SizeBytes,
                    LastModifiedUtc: modifiedUtc,
                    Category: category);

                if (heap.Count < maxResults)
                {
                    heap.Enqueue(candidate, candidate);
                }
                else
                {
                    heap.EnqueueDequeue(candidate, candidate);
                }
            }
        }

        var topCandidates = new List<CandidateMatch>(heap.Count);
        while (heap.Count > 0)
        {
            topCandidates.Add(heap.Dequeue());
        }

        // Reverse from eviction order (worst-first) into presentation order (best-first)
        topCandidates.Sort(CreateDisplayComparer(sortOrder));

        var matches = new List<FileSearchMatch>(topCandidates.Count);
        for (var i = 0; i < topCandidates.Count; i++)
        {
            var c = topCandidates[i];
            var fullPath = CombinePath(c.FolderPath, c.FileName);
            var isProtected = _protectedPathPolicy.IsProtected(fullPath);

            matches.Add(new FileSearchMatch(
                FullPath: fullPath,
                FileName: c.FileName,
                FolderPath: c.FolderPath,
                Extension: c.Extension,
                SizeBytes: c.SizeBytes,
                LastModifiedUtc: c.LastModifiedUtc,
                Category: c.Category,
                IsProtected: isProtected));
        }

        sw.Stop();
        return new FileSearchResult(
            Query: query.RawQuery,
            Matches: matches,
            TotalMatchedCount: totalMatchedCount,
            TotalMatchedBytes: totalMatchedBytes,
            Duration: sw.Elapsed,
            IsTruncated: totalMatchedCount > matches.Count);
    }

    private static Comparer<CandidateMatch> CreateDisplayComparer(FileSearchSortOrder sortOrder) => sortOrder switch
    {
        FileSearchSortOrder.ModifiedDescending => Comparer<CandidateMatch>.Create(static (a, b) =>
        {
            var cmp = b.LastModifiedUtc.CompareTo(a.LastModifiedUtc);
            return cmp != 0 ? cmp : b.SizeBytes.CompareTo(a.SizeBytes);
        }),
        FileSearchSortOrder.NameAscending => Comparer<CandidateMatch>.Create(static (a, b) =>
        {
            var cmp = StringComparer.OrdinalIgnoreCase.Compare(a.FileName, b.FileName);
            return cmp != 0 ? cmp : b.SizeBytes.CompareTo(a.SizeBytes);
        }),
        _ => Comparer<CandidateMatch>.Create(static (a, b) =>
        {
            var cmp = b.SizeBytes.CompareTo(a.SizeBytes);
            return cmp != 0 ? cmp : StringComparer.OrdinalIgnoreCase.Compare(a.FileName, b.FileName);
        })
    };

    private static Comparer<CandidateMatch> CreateEvictionComparer(FileSearchSortOrder sortOrder)
    {
        var display = CreateDisplayComparer(sortOrder);
        // PriorityQueue dequeues the smallest priority; invert display order so worst items are evicted first.
        return Comparer<CandidateMatch>.Create((a, b) => display.Compare(b, a));
    }

    private static string CombinePath(string folderPath, string fileName)
    {
        return folderPath.EndsWith('\\') || folderPath.EndsWith('/')
            ? folderPath + fileName
            : $"{folderPath}\\{fileName}";
    }

    private readonly record struct CandidateMatch(
        string FileName,
        string FolderPath,
        string Extension,
        long SizeBytes,
        DateTime LastModifiedUtc,
        FileCategory Category);
}
