using System.Globalization;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Core.Analysis;
using SimpleDisk.Core.Duplicates;
using SimpleDisk.Core.Entities;
using SimpleDisk.Core.Enums;
using SimpleDisk.Core.Formatting;
using SimpleDisk.Core.Insights;
using SimpleDisk.Core.Models;
using SimpleDisk.Core.Recommendations;

namespace SimpleDisk.Application.Services;

/// <summary>
/// Rule-based, fully explainable local storage insight and scan comparison engine.
/// </summary>
public sealed class StorageInsightEngine : IStorageInsightEngine
{
    public IReadOnlyList<StorageInsight> GenerateInsights(
        ScanSession session,
        StorageAnalysisResult analysis,
        DuplicateScanResult? duplicates,
        IReadOnlyList<Recommendation> recommendations,
        IReadOnlyList<QuarantineItem> activeQuarantine,
        ScanComparisonReport? comparisonWithPrevious)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(analysis);
        ArgumentNullException.ThrowIfNull(recommendations);
        ArgumentNullException.ThrowIfNull(activeQuarantine);

        var insights = new List<StorageInsight>();

        // 1. High capacity usage warning (> 90% full)
        if (session.Drive.UsagePercentage >= 90.0)
        {
            insights.Add(new StorageInsight(
                Id: "insight.drive_nearly_full",
                Title: $"Drive {session.Drive.DriveLetter} is {session.Drive.UsagePercentage:F1}% full",
                Summary: $"Only {ByteSizeFormatter.Format(session.Drive.FreeBytes)} of free space remains on {session.Drive.DisplayName}.",
                WhyExplanation: "Windows and SSD controllers perform best when at least 10% free capacity is available for wear leveling and temporary paging.",
                SeverityBadge: "Attention"));
        }

        // 2. Top 3 folders concentration insight
        if (analysis.TopFolders.Count > 0 && analysis.TotalScannedBytes > 0)
        {
            var top3 = analysis.TopFolders.Take(3).ToList();
            var top3Bytes = top3.Sum(f => f.TotalBytes);
            var top3Pct = (double)top3Bytes / analysis.TotalScannedBytes * 100.0;
            var folderNames = string.Join(", ", top3.Select(f => f.FolderName));

            insights.Add(new StorageInsight(
                Id: "insight.top_folders_share",
                Title: $"Your top {top3.Count} folder(s) use {top3Pct:F1}% of scanned space",
                Summary: $"{folderNames} account for {ByteSizeFormatter.Format(top3Bytes)} of {ByteSizeFormatter.Format(analysis.TotalScannedBytes)}.",
                WhyExplanation: "Calculated directly from the bottom-up folder totals in your latest scan index.",
                SeverityBadge: "Info"));
        }

        // 3. Safe reclaimable junk insight
        var safeBytes = recommendations
            .Where(r => r.Risk == RiskLevel.Safe)
            .Sum(r => r.TotalBytes);

        if (safeBytes > 0)
        {
            insights.Add(new StorageInsight(
                Id: "insight.safe_reclaimable",
                Title: $"{ByteSizeFormatter.Format(safeBytes)} can be safely reclaimed right now",
                Summary: "Safe temporary caches and OS metadata leftovers were detected with zero impact to personal files.",
                WhyExplanation: "Computed from allowlisted Safe-tier cleanup rules (user temp files, browser caches, and OS thumbnail leftovers).",
                SeverityBadge: "Safe"));
        }

        // 4. Duplicate waste insight
        if (duplicates is not null && duplicates.TotalReclaimableBytes > 0)
        {
            insights.Add(new StorageInsight(
                Id: "insight.duplicate_waste",
                Title: $"Exact duplicates waste {ByteSizeFormatter.Format(duplicates.TotalReclaimableBytes)}",
                Summary: $"{duplicates.Groups.Count:N0} duplicate group(s) ({duplicates.TotalDuplicateFiles:N0} redundant copies) found.",
                WhyExplanation: "Verified via 64 KB head/tail hashing and full SHA-256 checksums, excluding NTFS hard links.",
                SeverityBadge: "Review"));
        }

        // 5. Growth vs previous scan insight
        if (comparisonWithPrevious is not null && comparisonWithPrevious.TotalBytesDelta != 0)
        {
            var grew = comparisonWithPrevious.TotalBytesDelta > 0;
            var deltaAbs = ByteSizeFormatter.Format(Math.Abs(comparisonWithPrevious.TotalBytesDelta));
            var topChangedFolder = comparisonWithPrevious.FolderDeltas.Count > 0
                ? comparisonWithPrevious.FolderDeltas[0]
                : null;

            insights.Add(new StorageInsight(
                Id: "insight.scan_delta",
                Title: grew
                    ? $"Used space grew by {deltaAbs} since the previous scan"
                    : $"Used space decreased by {deltaAbs} since the previous scan",
                Summary: topChangedFolder is not null
                    ? $"Largest folder change: '{topChangedFolder.Name}' ({(topChangedFolder.DeltaBytes >= 0 ? "+" : "-")}{ByteSizeFormatter.Format(Math.Abs(topChangedFolder.DeltaBytes))})."
                    : "Compared against your previous scan snapshot stored in SQLite.",
                WhyExplanation: "Computed by comparing compact top-folder and category snapshots between the two most recent scans of this volume.",
                SeverityBadge: "Trend"));
        }

        // 6. Quarantine holding space insight
        var quarantineBytes = activeQuarantine
            .Where(q => q.Status == SimpleDisk.Core.Cleanup.QuarantineItemStatus.Quarantined)
            .Sum(q => q.SizeBytes);

        if (quarantineBytes > 0)
        {
            insights.Add(new StorageInsight(
                Id: "insight.quarantine_held",
                Title: $"Quarantine holds {ByteSizeFormatter.Format(quarantineBytes)} you can restore or purge",
                Summary: "Quarantined files on removable drives are never purged automatically without your confirmation.",
                WhyExplanation: "SimpleDisk keeps quarantined items in .SimpleDisk_Quarantine until you manually purge or restore them.",
                SeverityBadge: "Info"));
        }

        // 7. Single-category dominance insight (one file type owns > 60% of scanned space)
        if (analysis.CategoryUsages.Count > 0 && analysis.TotalScannedBytes > 0)
        {
            var dominant = analysis.CategoryUsages
                .OrderByDescending(c => c.TotalBytes)
                .FirstOrDefault(c => c.PercentageOfTotal >= 60.0);

            if (dominant is not null)
            {
                var tip = dominant.Category switch
                {
                    FileCategory.Video => "Consider archiving finished projects to external storage or a NAS.",
                    FileCategory.Images => "Consider offloading older photos to a cloud backup or external drive.",
                    FileCategory.Archives => "Review old ZIP/RAR archives — many may be redundant backups you can delete.",
                    FileCategory.CodeDev => "Run the Junk Files scanner to find node_modules, build outputs, and Python caches.",
                    FileCategory.DatabasesVirtualDisks => "Review virtual machine snapshots and large database files for consolidation.",
                    FileCategory.Installers => "Installer packages in Downloads can often be safely removed after installation.",
                    _ => "Review this category in Storage Analyzer for quick wins."
                };

                insights.Add(new StorageInsight(
                    Id: "insight.category_dominance",
                    Title: $"{dominant.DisplayName} files dominate at {dominant.PercentageOfTotal:F1}% of scanned space",
                    Summary: $"{ByteSizeFormatter.Format(dominant.TotalBytes)} across {dominant.FileCount:N0} file(s) in the {dominant.DisplayName} category. {tip}",
                    WhyExplanation: "Computed from per-category byte totals in the latest scan. A single category exceeding 60% often indicates a targeted cleanup opportunity.",
                    SeverityBadge: "Info"));
            }
        }

        // 8. Stale modified files insight (> 40% of scanned bytes not modified in over a year)
        if (analysis.AgeBuckets.Count > 0 && analysis.TotalScannedBytes > 0)
        {
            var stale = analysis.AgeBuckets.FirstOrDefault(b => b.Bucket == FileAgeBucket.Over1Year);
            if (stale is not null)
            {
                var staleRatio = analysis.TotalScannedBytes > 0
                    ? (double)stale.ModifiedBytes / analysis.TotalScannedBytes
                    : 0.0;

                if (staleRatio >= 0.40)
                {
                    insights.Add(new StorageInsight(
                        Id: "insight.stale_files_ratio",
                        Title: $"{staleRatio * 100.0:F0}% of scanned files have not been modified in over a year",
                        Summary: $"{ByteSizeFormatter.Format(stale.ModifiedBytes)} ({stale.ModifiedFileCount:N0} file(s)) were last modified more than 12 months ago — candidates for archiving or deletion.",
                        WhyExplanation: "Uses Last Modified timestamps from the NTFS/exFAT directory entries. Last Accessed is intentionally excluded because Windows often disables NtfsDisableLastAccessUpdate for performance.",
                        SeverityBadge: "Review"));
                }
            }
        }

        // 9. Developer artifacts insight (node_modules, .NET build outputs, Python __pycache__)
        var devRuleIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "rule.node_modules",
            "rule.dotnet_build_artifacts",
            "rule.python_pycache"
        };

        var devRecs = recommendations.Where(r => devRuleIds.Contains(r.RuleId)).ToList();
        if (devRecs.Count > 0)
        {
            var devBytes = devRecs.Sum(r => r.TotalBytes);
            var ruleNames = string.Join(", ", devRecs.Select(r => r.Title));

            insights.Add(new StorageInsight(
                Id: "insight.dev_artifacts",
                Title: $"Developer caches and build artifacts waste {ByteSizeFormatter.Format(devBytes)}",
                Summary: $"Found: {ruleNames}. These are fully rebuildable — safe to delete and recreate on next build or install.",
                WhyExplanation: "Detected by allowlisted rules that only match well-known rebuildable directories (node_modules, bin/obj build outputs, __pycache__). No source files are ever matched.",
                SeverityBadge: "Review"));
        }

        return insights;
    }

    public StorageHealthReport ComputeHealthScore(
        DriveDescriptor drive,
        long totalScannedBytes,
        long safeJunkBytes,
        long duplicateWastedBytes)
    {
        ArgumentNullException.ThrowIfNull(drive);

        // Transparent, deterministic 100-point formula documented in docs/DECISIONS.md:
        // - Free Space Component (0..50 pts): 50 pts if >= 20% free; scales linearly down to 0 pts at 0% free.
        // - Safe Junk Component (0..25 pts): 25 pts if safe junk is 0% of scanned bytes; scales down if >= 10% of scanned bytes.
        // - Duplicate Waste Component (0..25 pts): 25 pts if duplicate waste is 0%; scales down if >= 10% of scanned bytes.
        var freeRatio = drive.TotalBytes > 0
            ? (double)drive.FreeBytes / drive.TotalBytes
            : 0.5;
        var freeScore = (int)Math.Round(Math.Clamp(freeRatio / 0.20, 0.0, 1.0) * 50.0);

        var denom = Math.Max(1L, totalScannedBytes);
        var junkRatio = (double)Math.Max(0L, safeJunkBytes) / denom;
        var junkScore = (int)Math.Round((1.0 - Math.Clamp(junkRatio / 0.10, 0.0, 1.0)) * 25.0);

        var dupRatio = (double)Math.Max(0L, duplicateWastedBytes) / denom;
        var dupScore = (int)Math.Round((1.0 - Math.Clamp(dupRatio / 0.10, 0.0, 1.0)) * 25.0);

        var overall = Math.Clamp(freeScore + junkScore + dupScore, 0, 100);
        var grade = overall switch
        {
            >= 85 => "Excellent",
            >= 70 => "Good",
            >= 50 => "Fair — Cleanup Recommended",
            _ => "Low Space / High Clutter"
        };

        var formula =
            $"Health Score {overall}/100 ({grade}) = Free Space ({freeScore}/50 pts) + Low Junk ({junkScore}/25 pts) + Low Duplicates ({dupScore}/25 pts).";

        return new StorageHealthReport(
            OverallScore: overall,
            GradeLabel: grade,
            FreeSpaceComponentScore: freeScore,
            JunkRatioComponentScore: junkScore,
            DuplicateWasteComponentScore: dupScore,
            FormulaExplanation: formula);
    }

    public ScanSnapshotRecord CreateSnapshotRecord(
        ScanSession session,
        StorageAnalysisResult analysis)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(analysis);

        var foldersPayload = string.Join(
            ';',
            analysis.TopFolders.Select(f =>
                string.Create(CultureInfo.InvariantCulture, $"{SanitizeToken(f.FolderName)}|{f.TotalBytes}")));

        var categoriesPayload = string.Join(
            ';',
            analysis.CategoryUsages.Select(c =>
                string.Create(CultureInfo.InvariantCulture, $"{SanitizeToken(c.DisplayName)}|{c.TotalBytes}")));

        return new ScanSnapshotRecord
        {
            ScanId = session.Id,
            VolumeId = session.Drive.VolumeId,
            CapturedAtUtc = session.EndedAtUtc ?? DateTimeOffset.UtcNow,
            TotalScannedBytes = analysis.TotalScannedBytes,
            TopFoldersPayload = foldersPayload,
            CategoryTotalsPayload = categoriesPayload
        };
    }

    public ScanComparisonReport CompareSnapshots(
        ScanSnapshotRecord earlier,
        ScanSnapshotRecord later)
    {
        ArgumentNullException.ThrowIfNull(earlier);
        ArgumentNullException.ThrowIfNull(later);

        var folderDeltas = ComputeDeltas(ParsePayload(earlier.TopFoldersPayload), ParsePayload(later.TopFoldersPayload));
        var categoryDeltas = ComputeDeltas(ParsePayload(earlier.CategoryTotalsPayload), ParsePayload(later.CategoryTotalsPayload));

        return new ScanComparisonReport(
            EarlierScanId: earlier.ScanId,
            LaterScanId: later.ScanId,
            EarlierDateUtc: earlier.CapturedAtUtc,
            LaterDateUtc: later.CapturedAtUtc,
            TotalBytesDelta: later.TotalScannedBytes - earlier.TotalScannedBytes,
            FolderDeltas: folderDeltas,
            CategoryDeltas: categoryDeltas);
    }

    private static string SanitizeToken(string input)
    {
        return input.Replace('|', '_').Replace(';', '_');
    }

    private static Dictionary<string, long> ParsePayload(string payload)
    {
        var dict = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(payload))
        {
            return dict;
        }

        var entries = payload.Split(';', StringSplitOptions.RemoveEmptyEntries);
        foreach (var entry in entries)
        {
            var parts = entry.Split('|');
            if (parts.Length == 2 && long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var bytes))
            {
                dict[parts[0]] = bytes;
            }
        }

        return dict;
    }

    private static List<ScanComparisonDiffItem> ComputeDeltas(
        Dictionary<string, long> earlierMap,
        Dictionary<string, long> laterMap)
    {
        var keys = earlierMap.Keys.Union(laterMap.Keys, StringComparer.OrdinalIgnoreCase);
        var list = new List<ScanComparisonDiffItem>();

        foreach (var key in keys)
        {
            var before = earlierMap.GetValueOrDefault(key, 0L);
            var after = laterMap.GetValueOrDefault(key, 0L);
            var delta = after - before;
            if (delta != 0 || after > 0)
            {
                list.Add(new ScanComparisonDiffItem(key, before, after, delta));
            }
        }

        return list
            .OrderByDescending(x => Math.Abs(x.DeltaBytes))
            .ToList();
    }
}
