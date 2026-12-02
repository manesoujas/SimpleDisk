using SimpleDisk.Core.Enums;
using SimpleDisk.Core.Models;

namespace SimpleDisk.Core.Cleanup;

public enum CleanupActionType
{
    MoveToRecycleBin = 0,
    MoveToQuarantine = 1,
    PermanentDelete = 2
}

public enum CleanupItemOutcomeStatus
{
    Succeeded = 0,
    Skipped = 1,
    Failed = 2
}

public enum QuarantineItemStatus
{
    Quarantined = 0,
    Restored = 1,
    Purged = 2
}

public sealed record CleanupActionItem(
    string FullPath,
    string FileName,
    long SizeBytes,
    long ExpectedLastModifiedTicks,
    CleanupActionType ActionType,
    string RecommendationId,
    string RuleId,
    string Reason,
    RiskLevel Risk,
    string? DuplicateGroupId = null,
    string? KeeperPath = null);

/// <summary>
/// Immutable, explicitly confirmed execution plan required by the single cleanup choke-point.
/// </summary>
public sealed class CleanupPlan
{
    public const string RequiredPermanentDeleteToken = "DELETE";

    public CleanupPlan(
        Guid operationId,
        DriveDescriptor targetDrive,
        IReadOnlyList<CleanupActionItem> actions,
        bool isDryRun)
    {
        ArgumentNullException.ThrowIfNull(targetDrive);
        ArgumentNullException.ThrowIfNull(actions);

        OperationId = operationId;
        TargetDrive = targetDrive;
        Actions = actions;
        IsDryRun = isDryRun;
        TotalBytes = actions.Sum(a => a.SizeBytes);
        HasCautionItems = actions.Any(a => a.Risk == RiskLevel.Caution);
        HasPermanentDeleteItems = actions.Any(a => a.ActionType == CleanupActionType.PermanentDelete);
    }

    public Guid OperationId { get; }

    public DriveDescriptor TargetDrive { get; }

    public IReadOnlyList<CleanupActionItem> Actions { get; }

    public bool IsDryRun { get; }

    public long TotalBytes { get; }

    public bool HasCautionItems { get; }

    public bool HasPermanentDeleteItems { get; }

    public bool IsConfirmedByUser { get; private set; }

    public bool CautionItemsConfirmed { get; private set; }

    public string? PermanentDeleteConfirmationText { get; private set; }

    /// <summary>
    /// Marks the plan as explicitly confirmed by the user after validating Caution and PermanentDelete safeguards.
    /// </summary>
    public void ConfirmByUser(bool confirmCautionItems = false, string? permanentDeleteConfirmationText = null)
    {
        if (HasCautionItems && !confirmCautionItems)
        {
            throw new InvalidOperationException("Cleanup plan contains Caution-level items that require explicit Caution confirmation.");
        }

        if (HasPermanentDeleteItems)
        {
            if (Actions.Any(a => a.ActionType == CleanupActionType.PermanentDelete && a.Risk == RiskLevel.Caution))
            {
                throw new InvalidOperationException("Permanent delete is strictly prohibited for Caution-level items.");
            }

            if (!string.Equals(permanentDeleteConfirmationText?.Trim(), RequiredPermanentDeleteToken, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"Permanent delete requires typing '{RequiredPermanentDeleteToken}' to confirm.");
            }
        }

        CautionItemsConfirmed = confirmCautionItems;
        PermanentDeleteConfirmationText = permanentDeleteConfirmationText;
        IsConfirmedByUser = true;
    }
}

public sealed record CleanupItemResult(
    string FullPath,
    long SizeBytes,
    CleanupActionType ActionType,
    CleanupItemOutcomeStatus Outcome,
    string Message,
    string? QuarantinePath = null);

public sealed class CleanupExecutionReport
{
    public required Guid OperationId { get; init; }

    public required DriveDescriptor TargetDrive { get; init; }

    public required bool IsDryRun { get; init; }

    public required DateTimeOffset ExecutedAtUtc { get; init; }

    public required IReadOnlyList<CleanupItemResult> ItemResults { get; init; }

    public int SucceededCount => ItemResults.Count(r => r.Outcome == CleanupItemOutcomeStatus.Succeeded);

    public int SkippedCount => ItemResults.Count(r => r.Outcome == CleanupItemOutcomeStatus.Skipped);

    public int FailedCount => ItemResults.Count(r => r.Outcome == CleanupItemOutcomeStatus.Failed);

    public long BytesReclaimed => ItemResults
        .Where(r => r.Outcome == CleanupItemOutcomeStatus.Succeeded)
        .Sum(r => r.SizeBytes);
}

