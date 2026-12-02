using SimpleDisk.Application.Abstractions;
using SimpleDisk.Core.Enums;
using SimpleDisk.Core.Indexing;
using SimpleDisk.Core.Recommendations;

namespace SimpleDisk.Application.Recommendations;

/// <summary>
/// 1. User temp files (%TEMP% / AppData\Local\Temp), older than 3 days (Safe).
/// </summary>
public sealed class UserTempFilesRule : IRecommendationRule
{
    public string RuleId => "rule.user_temp";
    public string Name => "User Temporary Files (> 3 days old)";
    public string Category => "Temporary Files";
    public RiskLevel Risk => RiskLevel.Safe;
    public bool AppliesToFixedDrives => true;
    public bool AppliesToRemovableDrives => false;

    public Recommendation? Evaluate(RecommendationRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var cutoff = context.ReferenceTimeUtc.AddDays(-3);

        var matches = context.AllFiles
            .Where(f => f.LastModifiedUtc <= cutoff && IsTempFolderPath(f.FolderPath))
            .Select(f => new RecommendationFileItem(f.FullPath, f.Name, f.FolderPath, f.SizeBytes, f.LastModifiedUtc))
            .ToList();

        if (matches.Count == 0)
        {
            return null;
        }

        return new Recommendation(
            id: $"rec_{RuleId}_{context.Session.Id:N}",
            ruleId: RuleId,
            title: Name,
            category: Category,
            risk: Risk,
            files: matches,
            reason: "Applications create temporary scratch files in AppData\\Local\\Temp that are no longer needed once the app closes. These files have not been modified in over 3 days.",
            impactIfRemoved: "None. Active files in use are skipped automatically.",
            isReversible: true,
            suggestedAction: context.DefaultActionForDrive,
            preselectedByDefault: true);
    }

    private static bool IsTempFolderPath(string folderPath)
    {
        var normalized = folderPath.Replace('/', '\\') + "\\";
        // Match only well-known temp directories — never match arbitrary \Temp\ substrings
        return normalized.Contains(@"\AppData\Local\Temp\", StringComparison.OrdinalIgnoreCase) ||
               normalized.Contains(@"\AppData\LocalLow\Temp\", StringComparison.OrdinalIgnoreCase) ||
               normalized.Contains(@"\Windows\Temp\", StringComparison.OrdinalIgnoreCase) ||
               normalized.Contains(@"\Users\Default\AppData\Local\Temp\", StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>
/// 2. Browser caches (Chrome, Edge, Firefox, Brave) — Cache folders only, NEVER cookies/passwords/history/sessions (Safe).
/// </summary>
public sealed class BrowserCacheRule : IRecommendationRule
{
    private static readonly string[] ForbiddenProfileFileKeywords =
    [
        "cookie", "login", "password", "history", "bookmark", "session", "Visited Links", "Web Data", "Preferences", "favicons", "places.sqlite", "key4.db", "logins.json"
    ];

    public string RuleId => "rule.browser_cache";
    public string Name => "Web Browser Cache (Chrome, Edge, Firefox, Brave)";
    public string Category => "Browser Cache";
    public RiskLevel Risk => RiskLevel.Safe;
    public bool AppliesToFixedDrives => true;
    public bool AppliesToRemovableDrives => false;

    public Recommendation? Evaluate(RecommendationRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var matches = context.AllFiles
            .Where(f => IsBrowserCacheOnlyPath(f.FolderPath, f.Name))
            .Select(f => new RecommendationFileItem(f.FullPath, f.Name, f.FolderPath, f.SizeBytes, f.LastModifiedUtc))
            .ToList();

        if (matches.Count == 0)
        {
            return null;
        }

        return new Recommendation(
            id: $"rec_{RuleId}_{context.Session.Id:N}",
            ruleId: RuleId,
            title: Name,
            category: Category,
            risk: Risk,
            files: matches,
            reason: "Web browsers store downloaded images, scripts, and media in dedicated Cache folders to speed up repeat visits. Cookies, saved passwords, history, and bookmarks are never touched.",
            impactIfRemoved: "Websites may take a moment longer to load images on your next visit while the cache rebuilds.",
            isReversible: true,
            suggestedAction: context.DefaultActionForDrive,
            preselectedByDefault: true);
    }

    public static bool IsBrowserCacheOnlyPath(string folderPath, string fileName)
    {
        if (ForbiddenProfileFileKeywords.Any(k => fileName.Contains(k, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        var norm = folderPath.Replace('/', '\\') + "\\";
        var isKnownBrowser =
            norm.Contains(@"\Google\Chrome\User Data\", StringComparison.OrdinalIgnoreCase) ||
            norm.Contains(@"\Microsoft\Edge\User Data\", StringComparison.OrdinalIgnoreCase) ||
            norm.Contains(@"\BraveSoftware\Brave-Browser\User Data\", StringComparison.OrdinalIgnoreCase) ||
            norm.Contains(@"\Vivaldi\User Data\", StringComparison.OrdinalIgnoreCase) ||
            norm.Contains(@"\Opera Software\Opera Stable\", StringComparison.OrdinalIgnoreCase) ||
            norm.Contains(@"\Opera Software\Opera GX Stable\", StringComparison.OrdinalIgnoreCase) ||
            norm.Contains(@"\Chromium\User Data\", StringComparison.OrdinalIgnoreCase) ||
            norm.Contains(@"\Mozilla\Firefox\Profiles\", StringComparison.OrdinalIgnoreCase);

        if (!isKnownBrowser)
        {
            return false;
        }

        return norm.Contains(@"\Cache\", StringComparison.OrdinalIgnoreCase) ||
               norm.Contains(@"\Code Cache\", StringComparison.OrdinalIgnoreCase) ||
               norm.Contains(@"\GPUCache\", StringComparison.OrdinalIgnoreCase) ||
               norm.Contains(@"\cache2\", StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>
/// 3. Windows Explorer thumbnail and icon caches (Safe).
/// </summary>
public sealed class ThumbnailIconCacheRule : IRecommendationRule
{
    public string RuleId => "rule.thumbnail_cache";
    public string Name => "Thumbnail & Icon Cache Databases";
    public string Category => "System Caches";
    public RiskLevel Risk => RiskLevel.Safe;
    public bool AppliesToFixedDrives => true;
    public bool AppliesToRemovableDrives => false;

    public Recommendation? Evaluate(RecommendationRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var matches = context.AllFiles
            .Where(f =>
                f.FolderPath.Replace('/', '\\').Contains(@"\Microsoft\Windows\Explorer", StringComparison.OrdinalIgnoreCase) &&
                (f.Name.StartsWith("thumbcache_", StringComparison.OrdinalIgnoreCase) ||
                 f.Name.StartsWith("iconcache_", StringComparison.OrdinalIgnoreCase)) &&
                f.Name.EndsWith(".db", StringComparison.OrdinalIgnoreCase))
            .Select(f => new RecommendationFileItem(f.FullPath, f.Name, f.FolderPath, f.SizeBytes, f.LastModifiedUtc))
            .ToList();

        if (matches.Count == 0)
        {
            return null;
        }

        return new Recommendation(
            id: $"rec_{RuleId}_{context.Session.Id:N}",
            ruleId: RuleId,
            title: Name,
            category: Category,
            risk: Risk,
            files: matches,
            reason: "Windows Explorer caches image and video preview thumbnails in local database files that grow over time.",
            impactIfRemoved: "Windows will automatically regenerate thumbnails the next time you open a folder with photos or videos.",
            isReversible: true,
            suggestedAction: context.DefaultActionForDrive,
            preselectedByDefault: true);
    }
}

/// <summary>
/// 4. User-level crash dumps and Windows Error Reporting archives (Safe).
/// </summary>
public sealed class UserCrashDumpsRule : IRecommendationRule
{
    public string RuleId => "rule.crash_dumps";
    public string Name => "Application Crash Dumps & Error Reports";
    public string Category => "Diagnostics & Logs";
    public RiskLevel Risk => RiskLevel.Safe;
    public bool AppliesToFixedDrives => true;
    public bool AppliesToRemovableDrives => false;

    public Recommendation? Evaluate(RecommendationRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var matches = context.AllFiles
            .Where(f =>
            {
                var norm = f.FolderPath.Replace('/', '\\');
                var inDumpFolder = norm.Contains(@"\CrashDumps", StringComparison.OrdinalIgnoreCase) ||
                                   norm.Contains(@"\Microsoft\Windows\WER", StringComparison.OrdinalIgnoreCase);
                var isDumpExt = f.Name.EndsWith(".dmp", StringComparison.OrdinalIgnoreCase) ||
                                f.Name.EndsWith(".mdmp", StringComparison.OrdinalIgnoreCase) ||
                                f.Name.EndsWith(".hdmp", StringComparison.OrdinalIgnoreCase) ||
                                f.Name.EndsWith(".wer", StringComparison.OrdinalIgnoreCase);
                return inDumpFolder && isDumpExt;
            })
            .Select(f => new RecommendationFileItem(f.FullPath, f.Name, f.FolderPath, f.SizeBytes, f.LastModifiedUtc))
            .ToList();

        if (matches.Count == 0)
        {
            return null;
        }

        return new Recommendation(
            id: $"rec_{RuleId}_{context.Session.Id:N}",
            ruleId: RuleId,
            title: Name,
            category: Category,
            risk: Risk,
            files: matches,
            reason: "Crash memory dumps (.dmp) and error reports (.wer) are diagnostic snapshots created when an app crashes.",
            impactIfRemoved: "None, unless you are actively debugging a recent application crash as a software developer.",
            isReversible: true,
            suggestedAction: context.DefaultActionForDrive,
            preselectedByDefault: true);
    }
}

/// <summary>
/// 5. Partial / incomplete downloads (.crdownload, .part, .tmp in Downloads, older than 7 days) (Review).
/// </summary>
public sealed class PartialDownloadsRule : IRecommendationRule
{
    public string RuleId => "rule.partial_downloads";
    public string Name => "Incomplete Browser Downloads (> 7 days old)";
    public string Category => "Downloads";
    public RiskLevel Risk => RiskLevel.Review;
    public bool AppliesToFixedDrives => true;
    public bool AppliesToRemovableDrives => true;

    public Recommendation? Evaluate(RecommendationRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var cutoff = context.ReferenceTimeUtc.AddDays(-7);

        var matches = context.AllFiles
            .Where(f =>
                f.LastModifiedUtc <= cutoff &&
                (f.FolderPath.Replace('/', '\\') + "\\").Contains(@"\Downloads\", StringComparison.OrdinalIgnoreCase) &&
                (f.Name.EndsWith(".crdownload", StringComparison.OrdinalIgnoreCase) ||
                 f.Name.EndsWith(".part", StringComparison.OrdinalIgnoreCase) ||
                 f.Name.EndsWith(".opdownload", StringComparison.OrdinalIgnoreCase) ||
                 f.Name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)))
            .Select(f => new RecommendationFileItem(f.FullPath, f.Name, f.FolderPath, f.SizeBytes, f.LastModifiedUtc))
            .ToList();

        if (matches.Count == 0)
        {
            return null;
        }

        return new Recommendation(
            id: $"rec_{RuleId}_{context.Session.Id:N}",
            ruleId: RuleId,
            title: Name,
            category: Category,
            risk: Risk,
            files: matches,
            reason: "These are partial files left behind by interrupted or cancelled browser downloads over 7 days ago.",
            impactIfRemoved: "Any paused download associated with these partial files cannot be resumed and would need to be restarted.",
            isReversible: true,
            suggestedAction: context.DefaultActionForDrive,
            preselectedByDefault: false);
    }
}

/// <summary>
/// 6. Old installers in Downloads (.exe, .msi, .iso, older than 90 days) (Review).
/// </summary>
public sealed class OldInstallersInDownloadsRule : IRecommendationRule
{
    public string RuleId => "rule.old_installers_downloads";
    public string Name => "Old Setup Installers in Downloads (> 90 days old)";
    public string Category => "Downloads";
    public RiskLevel Risk => RiskLevel.Review;
    public bool AppliesToFixedDrives => true;
    public bool AppliesToRemovableDrives => true;

    public Recommendation? Evaluate(RecommendationRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var cutoff = context.ReferenceTimeUtc.AddDays(-90);

        var matches = context.AllFiles
            .Where(f =>
                f.LastModifiedUtc <= cutoff &&
                (f.FolderPath.Replace('/', '\\') + "\\").Contains(@"\Downloads\", StringComparison.OrdinalIgnoreCase) &&
                (f.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                 f.Name.EndsWith(".msi", StringComparison.OrdinalIgnoreCase) ||
                 f.Name.EndsWith(".msix", StringComparison.OrdinalIgnoreCase) ||
                 f.Name.EndsWith(".iso", StringComparison.OrdinalIgnoreCase)))
            .Select(f => new RecommendationFileItem(f.FullPath, f.Name, f.FolderPath, f.SizeBytes, f.LastModifiedUtc))
            .ToList();

        if (matches.Count == 0)
        {
            return null;
        }

        return new Recommendation(
            id: $"rec_{RuleId}_{context.Session.Id:N}",
            ruleId: RuleId,
            title: Name,
            category: Category,
            risk: Risk,
            files: matches,
            reason: "Downloaded program installers (.exe, .msi, .iso) over 90 days old are usually no longer needed after the software is installed.",
            impactIfRemoved: "Installed programs will keep working normally, but you would need to re-download the installer to reinstall offline.",
            isReversible: true,
            suggestedAction: context.DefaultActionForDrive,
            preselectedByDefault: false);
    }
}

/// <summary>
/// 7. Old log files in user-space (.log, older than 30 days) (Review).
/// </summary>
public sealed class OldUserLogsRule : IRecommendationRule
{
    public string RuleId => "rule.old_user_logs";
    public string Name => "Old Application Log Files (> 30 days old)";
    public string Category => "Diagnostics & Logs";
    public RiskLevel Risk => RiskLevel.Review;
    public bool AppliesToFixedDrives => true;
    public bool AppliesToRemovableDrives => true;

    public Recommendation? Evaluate(RecommendationRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var cutoff = context.ReferenceTimeUtc.AddDays(-30);

        var matches = context.AllFiles
            .Where(f =>
                f.SizeBytes > 0 &&
                f.LastModifiedUtc <= cutoff &&
                f.Name.EndsWith(".log", StringComparison.OrdinalIgnoreCase))
            .Select(f => new RecommendationFileItem(f.FullPath, f.Name, f.FolderPath, f.SizeBytes, f.LastModifiedUtc))
            .ToList();

        if (matches.Count == 0)
        {
            return null;
        }

        return new Recommendation(
            id: $"rec_{RuleId}_{context.Session.Id:N}",
            ruleId: RuleId,
            title: Name,
            category: Category,
            risk: Risk,
            files: matches,
            reason: "Plain-text application log files (.log) older than 30 days record historical diagnostic events.",
            impactIfRemoved: "Historical diagnostic logs for those events will no longer be available for troubleshooting.",
            isReversible: true,
            suggestedAction: context.DefaultActionForDrive,
            preselectedByDefault: false);
    }
}

/// <summary>
/// 8. Backup leftovers (.bak, .old) older than 90 days (Review).
/// </summary>
public sealed class BackupLeftoversRule : IRecommendationRule
{
    public string RuleId => "rule.backup_leftovers";
    public string Name => "Old Backup Leftover Files (.bak, .old > 90 days)";
    public string Category => "Backup Leftovers";
    public RiskLevel Risk => RiskLevel.Review;
    public bool AppliesToFixedDrives => true;
    public bool AppliesToRemovableDrives => true;

    public Recommendation? Evaluate(RecommendationRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var cutoff = context.ReferenceTimeUtc.AddDays(-90);

        var matches = context.AllFiles
            .Where(f =>
                f.SizeBytes > 0 &&
                f.LastModifiedUtc <= cutoff &&
                (f.Name.EndsWith(".bak", StringComparison.OrdinalIgnoreCase) ||
                 f.Name.EndsWith(".old", StringComparison.OrdinalIgnoreCase)))
            .Select(f => new RecommendationFileItem(f.FullPath, f.Name, f.FolderPath, f.SizeBytes, f.LastModifiedUtc))
            .ToList();

        if (matches.Count == 0)
        {
            return null;
        }

        return new Recommendation(
            id: $"rec_{RuleId}_{context.Session.Id:N}",
            ruleId: RuleId,
            title: Name,
            category: Category,
            risk: Risk,
            files: matches,
            reason: "Editors and updaters often save .bak or .old copies before modifying a file. These backup copies are over 90 days old.",
            impactIfRemoved: "You will no longer be able to revert to those 90+ day old .bak/.old copies.",
            isReversible: true,
            suggestedAction: context.DefaultActionForDrive,
            preselectedByDefault: false);
    }
}

/// <summary>
/// 9. Empty folders (excluding protected paths and structural app folders) (Review).
/// </summary>
public sealed class EmptyFoldersRule : IRecommendationRule
{
    public string RuleId => "rule.empty_folders";
    public string Name => "Empty Folders";
    public string Category => "Folder Hygiene";
    public RiskLevel Risk => RiskLevel.Review;
    public bool AppliesToFixedDrives => true;
    public bool AppliesToRemovableDrives => true;

    public Recommendation? Evaluate(RecommendationRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var emptyFolders = new List<RecommendationFileItem>();
        var stack = new Stack<FolderNode>();
        foreach (var child in context.Session.RootNode.Subfolders)
        {
            stack.Push(child);
        }

        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (node.Name.StartsWith(".SimpleDisk", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (node.TotalFileCount == 0 && node.Subfolders.Count == 0)
            {
                if (!context.ProtectedPathPolicy.IsProtected(node.FullPath) &&
                    !node.FullPath.Contains(@"\AppData\", StringComparison.OrdinalIgnoreCase))
                {
                    emptyFolders.Add(new RecommendationFileItem(
                        FullPath: node.FullPath,
                        FileName: node.Name,
                        FolderPath: node.Parent?.FullPath ?? context.Session.Drive.RootPath,
                        SizeBytes: 0,
                        LastModifiedUtc: new DateTime(node.LastModifiedTicks, DateTimeKind.Utc)));
                }
            }
            else
            {
                foreach (var sub in node.Subfolders)
                {
                    stack.Push(sub);
                }
            }
        }

        if (emptyFolders.Count == 0)
        {
            return null;
        }

        return new Recommendation(
            id: $"rec_{RuleId}_{context.Session.Id:N}",
            ruleId: RuleId,
            title: Name,
            category: Category,
            risk: Risk,
            files: emptyFolders,
            reason: "These directories contain zero files and zero non-empty subdirectories.",
            impactIfRemoved: "Clutter is reduced; review to make sure an empty folder is not an intentional placeholder.",
            isReversible: true,
            suggestedAction: context.DefaultActionForDrive,
            preselectedByDefault: false);
    }
}

/// <summary>
/// 10. Removable/external drive OS metadata leftovers (Thumbs.db, .DS_Store, __MACOSX, .Trashes, .Spotlight-V100, .fseventsd, found.000) (Safe).
/// </summary>
public sealed class RemovableDriveJunkRule : IRecommendationRule
{
    private static readonly HashSet<string> RemovableJunkFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Thumbs.db",
        "ehthumbs.db",
        ".DS_Store",
        "._.DS_Store"
    };

    private static readonly string[] RemovableJunkFolderTokens =
    [
        @"\__MACOSX\",
        @"\.Trashes\",
        @"\.Spotlight-V100\",
        @"\.fseventsd\",
        @"\found.000\"
    ];

    public string RuleId => "rule.removable_os_junk";
    public string Name => "Removable Drive OS Metadata Leftovers (Thumbs.db, .DS_Store, CHKDSK)";
    public string Category => "Removable Drive Junk";
    public RiskLevel Risk => RiskLevel.Safe;
    public bool AppliesToFixedDrives => true;
    public bool AppliesToRemovableDrives => true;

    public Recommendation? Evaluate(RecommendationRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var matches = context.AllFiles
            .Where(f =>
            {
                if (RemovableJunkFileNames.Contains(f.Name) || f.Name.StartsWith("._", StringComparison.Ordinal))
                {
                    return true;
                }

                var norm = f.FolderPath.Replace('/', '\\') + "\\";
                return RemovableJunkFolderTokens.Any(t => norm.Contains(t, StringComparison.OrdinalIgnoreCase));
            })
            .Select(f => new RecommendationFileItem(f.FullPath, f.Name, f.FolderPath, f.SizeBytes, f.LastModifiedUtc))
            .ToList();

        if (matches.Count == 0)
        {
            return null;
        }

        return new Recommendation(
            id: $"rec_{RuleId}_{context.Session.Id:N}",
            ruleId: RuleId,
            title: Name,
            category: Category,
            risk: Risk,
            files: matches,
            reason: "Windows and macOS create hidden metadata files (Thumbs.db, .DS_Store, __MACOSX, .Spotlight-V100, found.000) on USB drives and external disks that waste space and clutter non-native devices.",
            impactIfRemoved: "None. Your personal documents, photos, and videos are untouched.",
            isReversible: true,
            suggestedAction: context.DefaultActionForDrive,
            preselectedByDefault: true);
    }
}

/// <summary>
/// 11. Duplicate files from Phase 4 (Review — keeper copy is ALWAYS preserved).
/// </summary>
public sealed class DuplicateFilesRecommendationRule : IRecommendationRule
{
    public string RuleId => "rule.exact_duplicates";
    public string Name => "Verified Exact Duplicate Files (Keeper Preserved)";
    public string Category => "Duplicate Files";
    public RiskLevel Risk => RiskLevel.Review;
    public bool AppliesToFixedDrives => true;
    public bool AppliesToRemovableDrives => true;

    public Recommendation? Evaluate(RecommendationRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.DuplicateResult is null || context.DuplicateResult.Groups.Count == 0)
        {
            return null;
        }

        var items = new List<RecommendationFileItem>();
        foreach (var group in context.DuplicateResult.Groups)
        {
            var keeper = group.SuggestedKeeper;
            foreach (var file in group.Files)
            {
                if (file.IsSuggestedKeeper ||
                    string.Equals(file.FullPath, keeper.FullPath, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                items.Add(new RecommendationFileItem(
                    FullPath: file.FullPath,
                    FileName: file.Name,
                    FolderPath: file.FolderPath,
                    SizeBytes: file.SizeBytes,
                    LastModifiedUtc: file.LastModifiedUtc,
                    DuplicateGroupId: group.GroupId,
                    KeeperPath: keeper.FullPath));
            }
        }

        if (items.Count == 0)
        {
            return null;
        }

        return new Recommendation(
            id: $"rec_{RuleId}_{context.Session.Id:N}",
            ruleId: RuleId,
            title: Name,
            category: Category,
            risk: Risk,
            files: items,
            reason: "These files are byte-for-byte SHA-256 identical copies of another file on your drive. SimpleDisk automatically preserves the suggested keeper copy in each group.",
            impactIfRemoved: "Redundant copies are removed while the primary keeper copy remains intact.",
            isReversible: true,
            suggestedAction: context.DefaultActionForDrive,
            preselectedByDefault: false);
    }
}

/// <summary>
/// 12. Large files not modified in 1+ year (Caution — phrased as 'worth reviewing', never auto-grouped as junk).
/// </summary>
public sealed class StaleLargeFilesRule : IRecommendationRule
{
    public string RuleId => "rule.stale_large_files";
    public string Name => "Large Files Worth Reviewing (Unmodified for 1+ Year)";
    public string Category => "Large Aged Files (Worth Reviewing)";
    public RiskLevel Risk => RiskLevel.Caution;
    public bool AppliesToFixedDrives => true;
    public bool AppliesToRemovableDrives => true;

    public Recommendation? Evaluate(RecommendationRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var cutoff = context.ReferenceTimeUtc.AddDays(-365);
        var threshold = Math.Max(50L * 1024 * 1024, context.LargeFileThresholdBytes);

        var matches = context.AllFiles
            .Where(f => f.SizeBytes >= threshold && f.LastModifiedUtc <= cutoff)
            .OrderByDescending(f => f.SizeBytes)
            .Take(200)
            .Select(f => new RecommendationFileItem(f.FullPath, f.Name, f.FolderPath, f.SizeBytes, f.LastModifiedUtc))
            .ToList();

        if (matches.Count == 0)
        {
            return null;
        }

        return new Recommendation(
            id: $"rec_{RuleId}_{context.Session.Id:N}",
            ruleId: RuleId,
            title: Name,
            category: Category,
            risk: Risk,
            files: matches,
            reason: "These are large files exceeding your size threshold that have not been modified in over a year. They are NOT classified as junk, but are worth reviewing if you no longer need them.",
            impactIfRemoved: "These may be personal archives, videos, or backups. Review each file carefully before selecting.",
            isReversible: true,
            suggestedAction: context.DefaultActionForDrive,
            preselectedByDefault: false);
    }
}

/// <summary>
/// 14. node_modules directories from JavaScript/Node projects (Review — can be rebuilt with npm/yarn install).
/// </summary>
public sealed class NodeModulesRule : IRecommendationRule
{
    public string RuleId => "rule.node_modules";
    public string Name => "node_modules Directories (Rebuildable npm/yarn Dependencies)";
    public string Category => "Developer Build Cache";
    public RiskLevel Risk => RiskLevel.Review;
    public bool AppliesToFixedDrives => true;
    public bool AppliesToRemovableDrives => true;

    public Recommendation? Evaluate(RecommendationRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // Two-pass accumulation: collect total size and latest modification date per node_modules root.
        // A node_modules tree can contain tens of thousands of files; we surface one item per root
        // with the accurate cumulative size so the user sees "node_modules (247 MB)" rather than a
        // misleading single-file size.
        var rootStats = new Dictionary<string, (long TotalBytes, DateTime LatestMod)>(StringComparer.OrdinalIgnoreCase);

        foreach (var f in context.AllFiles)
        {
            var norm = f.FolderPath.Replace('/', '\\');
            var nodeIdx = IndexOfNodeModulesSegment(norm);
            if (nodeIdx < 0)
            {
                continue;
            }

            // The node_modules root is everything up to and including \node_modules
            var rootEnd = nodeIdx + @"\node_modules".Length;
            var nodeModulesRoot = norm[..rootEnd];

            if (rootStats.TryGetValue(nodeModulesRoot, out var existing))
            {
                rootStats[nodeModulesRoot] = (
                    existing.TotalBytes + f.SizeBytes,
                    f.LastModifiedUtc > existing.LatestMod ? f.LastModifiedUtc : existing.LatestMod);
            }
            else
            {
                rootStats[nodeModulesRoot] = (f.SizeBytes, f.LastModifiedUtc);
            }
        }

        var items = rootStats
            .Select(kvp => new RecommendationFileItem(
                FullPath: kvp.Key,
                FileName: "node_modules",
                FolderPath: Path.GetDirectoryName(kvp.Key) ?? kvp.Key,
                SizeBytes: kvp.Value.TotalBytes,
                LastModifiedUtc: kvp.Value.LatestMod))
            .ToList();

        if (items.Count == 0)
        {
            return null;
        }

        return new Recommendation(
            id: $"rec_{RuleId}_{context.Session.Id:N}",
            ruleId: RuleId,
            title: Name,
            category: Category,
            risk: Risk,
            files: items,
            reason: "node_modules directories contain downloaded npm/yarn package dependencies that can be entirely regenerated by running 'npm install' or 'yarn' in the project root.",
            impactIfRemoved: "You will need to run 'npm install' or 'yarn' in each project before the project can be built or run again. No source code is affected.",
            isReversible: true,
            suggestedAction: context.DefaultActionForDrive,
            preselectedByDefault: false);
    }

    private static int IndexOfNodeModulesSegment(string normalizedPath)
    {
        // Match \node_modules\ as a full path segment (not a prefix)
        const string token = @"\node_modules";
        var idx = 0;
        while (true)
        {
            var found = normalizedPath.IndexOf(token, idx, StringComparison.OrdinalIgnoreCase);
            if (found < 0)
            {
                return -1;
            }

            var afterToken = found + token.Length;
            if (afterToken >= normalizedPath.Length || normalizedPath[afterToken] == '\\')
            {
                return found;
            }

            idx = found + 1;
        }
    }
}

/// <summary>
/// 15. .NET/MSBuild bin and obj output directories (Review — fully rebuildable).
/// </summary>
public sealed class DotNetBuildArtifactsRule : IRecommendationRule
{
    private static readonly HashSet<string> BuildOutputDirNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Debug",
        "Release",
        "x86",
        "x64",
        "AnyCPU",
        "net9.0",
        "net9.0-windows",
        "net10.0",
        "net10.0-windows",
        "net8.0",
        "net8.0-windows",
        "net7.0",
        "net6.0",
        "netstandard2.0",
        "netstandard2.1"
    };

    public string RuleId => "rule.dotnet_build_artifacts";
    public string Name => ".NET Build Output (bin/obj Directories — Fully Rebuildable)";
    public string Category => "Developer Build Cache";
    public RiskLevel Risk => RiskLevel.Review;
    public bool AppliesToFixedDrives => true;
    public bool AppliesToRemovableDrives => false;

    public Recommendation? Evaluate(RecommendationRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // Two-pass accumulation: sum all file sizes under each distinct bin/obj root so that
        // the displayed size is the true directory total (e.g. "bin/ (84 MB)") rather than a
        // misleading single-file size.
        var rootStats = new Dictionary<string, (long TotalBytes, DateTime LatestMod)>(StringComparer.OrdinalIgnoreCase);

        foreach (var f in context.AllFiles)
        {
            var norm = f.FolderPath.Replace('/', '\\');
            if (!TryGetBuildOutputRoot(norm, out var buildRoot) || buildRoot is null)
            {
                continue;
            }

            if (rootStats.TryGetValue(buildRoot, out var existing))
            {
                rootStats[buildRoot] = (
                    existing.TotalBytes + f.SizeBytes,
                    f.LastModifiedUtc > existing.LatestMod ? f.LastModifiedUtc : existing.LatestMod);
            }
            else
            {
                rootStats[buildRoot] = (f.SizeBytes, f.LastModifiedUtc);
            }
        }

        var items = rootStats
            .Select(kvp => new RecommendationFileItem(
                FullPath: kvp.Key,
                FileName: Path.GetFileName(kvp.Key) ?? kvp.Key,
                FolderPath: Path.GetDirectoryName(kvp.Key) ?? kvp.Key,
                SizeBytes: kvp.Value.TotalBytes,
                LastModifiedUtc: kvp.Value.LatestMod))
            .ToList();

        if (items.Count == 0)
        {
            return null;
        }

        return new Recommendation(
            id: $"rec_{RuleId}_{context.Session.Id:N}",
            ruleId: RuleId,
            title: Name,
            category: Category,
            risk: Risk,
            files: items,
            reason: ".NET projects generate compiled assemblies, PDBs, and intermediate build files in bin/ and obj/ subdirectories. These are fully regenerated every time the project is built.",
            impactIfRemoved: "You will need to rebuild the project in Visual Studio or with 'dotnet build'. No source code (.cs, .csproj) files are touched.",
            isReversible: true,
            suggestedAction: context.DefaultActionForDrive,
            preselectedByDefault: false);
    }

    private static bool TryGetBuildOutputRoot(string normalizedFolderPath, out string? buildRoot)
    {
        // Match only \bin\ or \obj\ segments that are genuine MSBuild output directories.
        // A genuine match requires the NEXT path segment to be a known build configuration
        // or TFM name (Debug, Release, net10.0, etc.) to avoid false-positives on
        // unrelated directories named "bin" (e.g. C:\Program Files\SomeTool\bin\).
        // Paths where bin/obj is the last segment (no config subfolder yet) are also matched
        // because they may contain direct output files before a configuration sub-folder exists.
        var parts = normalizedFolderPath.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < parts.Length; i++)
        {
            if (!string.Equals(parts[i], "bin", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(parts[i], "obj", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // Skip if the next segment exists but is not a recognized build configuration/TFM.
            if (i + 1 < parts.Length && !BuildOutputDirNames.Contains(parts[i + 1]))
            {
                continue;
            }

            // Build the root path up to and including the bin/obj folder.
            var rootParts = new ArraySegment<string>(parts, 0, i + 1);
            var root = (normalizedFolderPath.Length >= 2 && normalizedFolderPath[1] == ':')
                ? normalizedFolderPath[0] + ":\\" + string.Join('\\', rootParts.Skip(1).ToArray())
                : string.Join('\\', rootParts.ToArray());

            buildRoot = root;
            return true;
        }

        buildRoot = null;
        return false;
    }
}

/// <summary>
/// 16. Python __pycache__ directories and .pyc bytecode files (Safe — always regenerated by Python).
/// </summary>
public sealed class PythonPycacheRule : IRecommendationRule
{
    public string RuleId => "rule.python_pycache";
    public string Name => "Python __pycache__ Bytecode Files (Automatically Regenerated)";
    public string Category => "Developer Build Cache";
    public RiskLevel Risk => RiskLevel.Safe;
    public bool AppliesToFixedDrives => true;
    public bool AppliesToRemovableDrives => true;

    public Recommendation? Evaluate(RecommendationRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var matches = context.AllFiles
            .Where(f =>
            {
                var norm = f.FolderPath.Replace('/', '\\');
                // Match files directly inside any __pycache__ directory
                if (norm.Contains(@"\__pycache__", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                // Also match standalone .pyc / .pyo files outside __pycache__
                return f.Name.EndsWith(".pyc", StringComparison.OrdinalIgnoreCase) ||
                       f.Name.EndsWith(".pyo", StringComparison.OrdinalIgnoreCase);
            })
            .Select(f => new RecommendationFileItem(f.FullPath, f.Name, f.FolderPath, f.SizeBytes, f.LastModifiedUtc))
            .ToList();

        if (matches.Count == 0)
        {
            return null;
        }

        return new Recommendation(
            id: $"rec_{RuleId}_{context.Session.Id:N}",
            ruleId: RuleId,
            title: Name,
            category: Category,
            risk: Risk,
            files: matches,
            reason: "Python automatically compiles .py source files into bytecode (.pyc) and stores them in __pycache__ directories to speed up subsequent imports. These are entirely disposable.",
            impactIfRemoved: "Python will silently regenerate all bytecode files the next time the scripts are imported or run. No functionality is affected.",
            isReversible: true,
            suggestedAction: context.DefaultActionForDrive,
            preselectedByDefault: true);
    }
}

/// <summary>
/// 17. Steam shader pre-compilation and download caches (Review — large, fully rebuildable).
/// </summary>
public sealed class SteamShaderCacheRule : IRecommendationRule
{
    public string RuleId => "rule.steam_shader_cache";
    public string Name => "Steam Shader Pre-Compilation Cache";
    public string Category => "Game Cache";
    public RiskLevel Risk => RiskLevel.Review;
    public bool AppliesToFixedDrives => true;
    public bool AppliesToRemovableDrives => false;

    public Recommendation? Evaluate(RecommendationRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var matches = context.AllFiles
            .Where(f =>
            {
                var norm = f.FolderPath.Replace('/', '\\');
                return norm.Contains(@"\Steam\shadercache\", StringComparison.OrdinalIgnoreCase) ||
                       norm.Contains(@"\Steam\steamapps\shadercache\", StringComparison.OrdinalIgnoreCase) ||
                       norm.Contains(@"\Steam\logs\", StringComparison.OrdinalIgnoreCase) ||
                       norm.Contains(@"\Steam\dumps\", StringComparison.OrdinalIgnoreCase);
            })
            .Select(f => new RecommendationFileItem(f.FullPath, f.Name, f.FolderPath, f.SizeBytes, f.LastModifiedUtc))
            .ToList();

        if (matches.Count == 0)
        {
            return null;
        }

        return new Recommendation(
            id: $"rec_{RuleId}_{context.Session.Id:N}",
            ruleId: RuleId,
            title: Name,
            category: Category,
            risk: Risk,
            files: matches,
            reason: "Steam pre-compiles game shaders and stores them in shadercache directories to reduce stuttering in games. These caches can grow to several gigabytes over time.",
            impactIfRemoved: "Games will re-compile shaders the next time they launch, which may cause brief stuttering during initial gameplay. No game saves or settings are affected.",
            isReversible: true,
            suggestedAction: context.DefaultActionForDrive,
            preselectedByDefault: false);
    }
}

/// <summary>
/// 13. User Cleanup Basket selections ("Your Selections" from Large Files / Duplicate Finder) (Review).
/// </summary>
public sealed class CleanupBasketRecommendationRule : IRecommendationRule
{
    public string RuleId => "rule.user_basket";
    public string Name => "Your Selections (Cleanup Basket)";
    public string Category => "Your Selections";
    public RiskLevel Risk => RiskLevel.Review;
    public bool AppliesToFixedDrives => true;
    public bool AppliesToRemovableDrives => true;

    public Recommendation? Evaluate(RecommendationRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.BasketItems.Count == 0)
        {
            return null;
        }

        var items = context.BasketItems
            .Select(b => new RecommendationFileItem(b.FullPath, b.FileName, b.FolderPath, b.SizeBytes, b.LastModifiedUtc))
            .ToList();

        return new Recommendation(
            id: $"rec_{RuleId}_{context.Session.Id:N}",
            ruleId: RuleId,
            title: Name,
            category: Category,
            risk: Risk,
            files: items,
            reason: "Files you manually marked for the Cleanup Basket from the Large Files or Duplicate Finder pages.",
            impactIfRemoved: "Selected files will be moved to the Windows Recycle Bin (fixed drives) or local Quarantine folder (removable drives).",
            isReversible: true,
            suggestedAction: context.DefaultActionForDrive,
            preselectedByDefault: false);
    }
}

