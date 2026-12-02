using SimpleDisk.Core.Enums;

namespace SimpleDisk.Core.Recommendations;

public enum SuggestedCleanupAction
{
    MoveToRecycleBin = 0,
    MoveToQuarantine = 1
}

public sealed record RecommendationFileItem(
    string FullPath,
    string FileName,
    string FolderPath,
    long SizeBytes,
    DateTime LastModifiedUtc,
    string? DuplicateGroupId = null,
    string? KeeperPath = null);

/// <summary>
/// Represents an explainable cleanup recommendation produced by a domain rule.
/// </summary>
public sealed class Recommendation
{
    public Recommendation(
        string id,
        string ruleId,
        string title,
        string category,
        RiskLevel risk,
        IReadOnlyList<RecommendationFileItem> files,
        string reason,
        string impactIfRemoved,
        bool isReversible,
        SuggestedCleanupAction suggestedAction,
        bool preselectedByDefault = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(ruleId);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(category);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        ArgumentException.ThrowIfNullOrWhiteSpace(impactIfRemoved);

        Id = id;
        RuleId = ruleId;
        Title = title;
        Category = category;
        Risk = risk;
        Files = files;
        TotalBytes = files.Sum(f => f.SizeBytes);
        Reason = reason;
        ImpactIfRemoved = impactIfRemoved;
        IsReversible = isReversible;
        SuggestedAction = suggestedAction;

        // Safety invariant: Review and Caution items are NEVER pre-selected by default.
        PreselectedByDefault = risk == RiskLevel.Safe && preselectedByDefault;
    }

    public string Id { get; }

    public string RuleId { get; }

    public string Title { get; }

    public string Category { get; }

    public RiskLevel Risk { get; }

    public IReadOnlyList<RecommendationFileItem> Files { get; }

    public long TotalBytes { get; }

    public string Reason { get; }

    public string ImpactIfRemoved { get; }

    public bool IsReversible { get; }

    public SuggestedCleanupAction SuggestedAction { get; }

    public bool PreselectedByDefault { get; }
}

