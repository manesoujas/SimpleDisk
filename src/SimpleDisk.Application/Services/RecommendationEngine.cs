using SimpleDisk.Application.Abstractions;
using SimpleDisk.Core.Categorization;
using SimpleDisk.Core.Duplicates;
using SimpleDisk.Core.Enums;
using SimpleDisk.Core.Indexing;
using SimpleDisk.Core.Models;
using SimpleDisk.Core.Policies;
using SimpleDisk.Core.Recommendations;

namespace SimpleDisk.Application.Services;

/// <summary>
/// Evaluates registered <see cref="IRecommendationRule"/> instances over a <see cref="ScanSession"/>
/// while strictly filtering out protected paths and user-configured exclusions.
/// </summary>
public sealed class RecommendationEngine : IRecommendationEngine
{
    private readonly IReadOnlyList<IRecommendationRule> _rules;
    private readonly IProtectedPathPolicy _protectedPathPolicy;
    private readonly ISettingsService _settingsService;
    private readonly ICleanupBasket _cleanupBasket;

    public RecommendationEngine(
        IEnumerable<IRecommendationRule> rules,
        IProtectedPathPolicy protectedPathPolicy,
        ISettingsService settingsService,
        ICleanupBasket cleanupBasket)
    {
        ArgumentNullException.ThrowIfNull(rules);
        _rules = rules.ToList();
        _protectedPathPolicy = protectedPathPolicy ?? throw new ArgumentNullException(nameof(protectedPathPolicy));
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _cleanupBasket = cleanupBasket ?? throw new ArgumentNullException(nameof(cleanupBasket));
    }

    public IReadOnlyList<Recommendation> LatestRecommendations { get; private set; } = [];

    public event EventHandler<IReadOnlyList<Recommendation>>? RecommendationsUpdated;

    public IReadOnlyList<IRecommendationRule> GetRegisteredRules() => _rules;

    public async Task<IReadOnlyList<Recommendation>> EvaluateAsync(
        ScanSession session,
        DuplicateScanResult? duplicateResult = null,
        DateTimeOffset? referenceTimeUtc = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        var settings = await _settingsService.GetSettingsAsync(cancellationToken).ConfigureAwait(false);
        var excludedPrefixes = settings.GetExcludedPaths();
        var disabledRuleIds = settings.GetDisabledRuleIds();
        var basketItems = _cleanupBasket.GetItems();
        var nowUtc = (referenceTimeUtc ?? DateTimeOffset.UtcNow).UtcDateTime;

        var results = await Task.Run(() =>
        {
            var flattenedFiles = FlattenSafeCandidateFiles(session, excludedPrefixes, cancellationToken);
            var safeBasketItems = basketItems
                .Where(b => !_protectedPathPolicy.IsProtected(b.FullPath) && !IsExcluded(b.FullPath, excludedPrefixes))
                .ToList();

            var defaultAction = session.Drive.HasRecycleBin
                ? SuggestedCleanupAction.MoveToRecycleBin
                : SuggestedCleanupAction.MoveToQuarantine;

            var isRemovableOrExternal = session.Drive.Kind is DriveKind.Removable or DriveKind.External;

            var context = new RecommendationRuleContext
            {
                Session = session,
                AllFiles = flattenedFiles,
                ProtectedPathPolicy = _protectedPathPolicy,
                DuplicateResult = duplicateResult,
                BasketItems = safeBasketItems,
                ReferenceTimeUtc = nowUtc,
                LargeFileThresholdBytes = settings.LargeFileThresholdBytes,
                DefaultActionForDrive = defaultAction
            };

            var recommendations = new List<Recommendation>();
            foreach (var rule in _rules)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (disabledRuleIds.Contains(rule.RuleId))
                {
                    continue;
                }

                if (isRemovableOrExternal && !rule.AppliesToRemovableDrives)
                {
                    continue;
                }

                if (!isRemovableOrExternal && !rule.AppliesToFixedDrives)
                {
                    continue;
                }

                var evaluated = rule.Evaluate(context);
                if (evaluated is null || evaluated.Files.Count == 0)
                {
                    continue;
                }

                // Final safety gate: guarantee no protected or excluded path ever escapes any rule
                var verifiedFiles = evaluated.Files
                    .Where(f => !_protectedPathPolicy.IsProtected(f.FullPath) && !IsExcluded(f.FullPath, excludedPrefixes))
                    .ToList();

                if (verifiedFiles.Count == 0)
                {
                    continue;
                }

                recommendations.Add(new Recommendation(
                    id: evaluated.Id,
                    ruleId: evaluated.RuleId,
                    title: evaluated.Title,
                    category: evaluated.Category,
                    risk: evaluated.Risk,
                    files: verifiedFiles,
                    reason: evaluated.Reason,
                    impactIfRemoved: evaluated.ImpactIfRemoved,
                    isReversible: evaluated.IsReversible,
                    suggestedAction: evaluated.SuggestedAction,
                    preselectedByDefault: evaluated.PreselectedByDefault));
            }

            return recommendations
                .OrderBy(r => r.Risk)
                .ThenByDescending(r => r.TotalBytes)
                .ToList();
        }, cancellationToken).ConfigureAwait(false);

        LatestRecommendations = results;
        RecommendationsUpdated?.Invoke(this, results);
        return results;
    }

    private List<FlattenedScannedFile> FlattenSafeCandidateFiles(
        ScanSession session,
        IReadOnlyList<string> excludedPrefixes,
        CancellationToken cancellationToken)
    {
        var categoryLookup = FileCategoryMap.BuildExtensionIdLookup(session.Extensions);
        var list = new List<FlattenedScannedFile>();
        var stack = new Stack<FolderNode>();
        stack.Push(session.RootNode);

        while (stack.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var folder = stack.Pop();
            if (folder.Name.StartsWith(".SimpleDisk_Quarantine", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (IsExcluded(folder.FullPath, excludedPrefixes))
            {
                continue;
            }

            // Skip entire subtree if the folder itself is a protected OS/system directory (unless it's Users/profile root which contains allowed subpaths)
            var files = folder.Files;
            for (var i = 0; i < files.Count; i++)
            {
                var f = files[i];
                if (f.IsCloudPlaceholder || f.IsReparsePoint)
                {
                    continue;
                }

                var fullPath = Path.Combine(folder.FullPath, f.Name);
                if (_protectedPathPolicy.IsProtected(fullPath) || IsExcluded(fullPath, excludedPrefixes))
                {
                    continue;
                }

                var category = f.ExtensionId < categoryLookup.Length
                    ? categoryLookup[f.ExtensionId]
                    : FileCategory.SystemOther;

                list.Add(new FlattenedScannedFile(
                    FullPath: fullPath,
                    Name: f.Name,
                    FolderPath: folder.FullPath,
                    SizeBytes: f.SizeBytes,
                    LastModifiedUtc: f.LastModifiedUtc,
                    Attributes: f.Attributes,
                    Category: category));
            }

            var subfolders = folder.Subfolders;
            for (var i = 0; i < subfolders.Count; i++)
            {
                stack.Push(subfolders[i]);
            }
        }

        return list;
    }

    private static bool IsExcluded(string path, IReadOnlyList<string> excludedPrefixes)
    {
        if (excludedPrefixes.Count == 0)
        {
            return false;
        }

        var norm = path.Replace('/', '\\').TrimEnd('\\');
        foreach (var ex in excludedPrefixes)
        {
            var cleanEx = ex.Replace('/', '\\').TrimEnd('\\');
            if (string.IsNullOrWhiteSpace(cleanEx))
            {
                continue;
            }

            if (norm.Equals(cleanEx, StringComparison.OrdinalIgnoreCase) ||
                norm.StartsWith(cleanEx + "\\", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}

