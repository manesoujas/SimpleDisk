using SimpleDisk.Core.Duplicates;
using SimpleDisk.Core.Enums;
using SimpleDisk.Core.Models;
using SimpleDisk.Core.Policies;
using SimpleDisk.Core.Recommendations;

namespace SimpleDisk.Application.Abstractions;

public sealed record FlattenedScannedFile(
    string FullPath,
    string Name,
    string FolderPath,
    long SizeBytes,
    DateTime LastModifiedUtc,
    FileAttributes Attributes,
    FileCategory Category);

public sealed class RecommendationRuleContext
{
    public required ScanSession Session { get; init; }

    public required IReadOnlyList<FlattenedScannedFile> AllFiles { get; init; }

    public required IProtectedPathPolicy ProtectedPathPolicy { get; init; }

    public required DuplicateScanResult? DuplicateResult { get; init; }

    public required IReadOnlyList<CleanupBasketItem> BasketItems { get; init; }

    public required DateTime ReferenceTimeUtc { get; init; }

    public required long LargeFileThresholdBytes { get; init; }

    public required SuggestedCleanupAction DefaultActionForDrive { get; init; }
}

/// <summary>
/// Represents a single allowlist-based cleanup recommendation rule.
/// </summary>
public interface IRecommendationRule
{
    string RuleId { get; }

    string Name { get; }

    string Category { get; }

    RiskLevel Risk { get; }

    bool AppliesToFixedDrives { get; }

    bool AppliesToRemovableDrives { get; }

    Recommendation? Evaluate(RecommendationRuleContext context);
}

/// <summary>
/// Evaluates all enabled recommendation rules against the active scan index while enforcing path safety policies.
/// </summary>
public interface IRecommendationEngine
{
    IReadOnlyList<Recommendation> LatestRecommendations { get; }

    event EventHandler<IReadOnlyList<Recommendation>>? RecommendationsUpdated;

    IReadOnlyList<IRecommendationRule> GetRegisteredRules();

    Task<IReadOnlyList<Recommendation>> EvaluateAsync(
        ScanSession session,
        DuplicateScanResult? duplicateResult = null,
        DateTimeOffset? referenceTimeUtc = null,
        CancellationToken cancellationToken = default);
}

