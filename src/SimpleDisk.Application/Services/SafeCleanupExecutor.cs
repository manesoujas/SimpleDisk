using SimpleDisk.Application.Abstractions;
using SimpleDisk.Core.Cleanup;
using SimpleDisk.Core.Entities;
using SimpleDisk.Core.Enums;
using SimpleDisk.Core.Models;
using SimpleDisk.Core.Policies;
using SimpleDisk.Core.Recommendations;

namespace SimpleDisk.Application.Services;

/// <summary>
/// SINGLE DESTRUCTIVE CHOKE-POINT for all cleanup, quarantine, restore, and purge operations in SimpleDisk.
/// Enforces confirmed CleanupPlan, protected-path rejection, pre-flight re-validation, duplicate keeper safeguard,
/// and same-volume quarantine rules.
/// </summary>
public sealed class SafeCleanupExecutor : ICleanupExecutor
{
    public const string QuarantineFolderName = ".SimpleDisk_Quarantine";

    private readonly IFileSystem _fileSystem;
    private readonly IProtectedPathPolicy _protectedPathPolicy;
    private readonly IQuarantineStore _quarantineStore;
    private readonly ISettingsService _settingsService;

    public SafeCleanupExecutor(
        IFileSystem fileSystem,
        IProtectedPathPolicy protectedPathPolicy,
        IQuarantineStore quarantineStore,
        ISettingsService settingsService)
    {
        _fileSystem = fileSystem ?? throw new ArgumentNullException(nameof(fileSystem));
        _protectedPathPolicy = protectedPathPolicy ?? throw new ArgumentNullException(nameof(protectedPathPolicy));
        _quarantineStore = quarantineStore ?? throw new ArgumentNullException(nameof(quarantineStore));
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
    }

    public CleanupPlan BuildPlan(
        DriveDescriptor targetDrive,
        IEnumerable<Recommendation> recommendations,
        IReadOnlySet<string> selectedPaths,
        bool isDryRun,
        bool usePermanentDelete = false)
    {
        ArgumentNullException.ThrowIfNull(targetDrive);
        ArgumentNullException.ThrowIfNull(recommendations);
        ArgumentNullException.ThrowIfNull(selectedPaths);

        // Action selection rule:
        // - Fixed drives with Recycle Bin default to MoveToRecycleBin
        // - Removable/external drives (no Recycle Bin) default to MoveToQuarantine on the same drive
        // - PermanentDelete is never allowed for Caution items
        var defaultMode = targetDrive.HasRecycleBin
            ? CleanupActionType.MoveToRecycleBin
            : CleanupActionType.MoveToQuarantine;

        var actions = new List<CleanupActionItem>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rec in recommendations)
        {
            foreach (var file in rec.Files)
            {
                if (!selectedPaths.Contains(file.FullPath) || !seenPaths.Add(file.FullPath))
                {
                    continue;
                }

                if (_protectedPathPolicy.IsProtected(file.FullPath, out var reason))
                {
                    throw new InvalidOperationException($"Cannot include protected path '{file.FullPath}' in CleanupPlan: {reason}");
                }

                var actionType = usePermanentDelete && rec.Risk != RiskLevel.Caution
                    ? CleanupActionType.PermanentDelete
                    : defaultMode;

                actions.Add(new CleanupActionItem(
                    FullPath: file.FullPath,
                    FileName: file.FileName,
                    SizeBytes: file.SizeBytes,
                    ExpectedLastModifiedTicks: file.LastModifiedUtc.Ticks,
                    ActionType: actionType,
                    RecommendationId: rec.Id,
                    RuleId: rec.RuleId,
                    Reason: rec.Reason,
                    Risk: rec.Risk,
                    DuplicateGroupId: file.DuplicateGroupId,
                    KeeperPath: file.KeeperPath));
            }
        }

        return new CleanupPlan(Guid.NewGuid(), targetDrive, actions, isDryRun);
    }

    public async Task<CleanupExecutionReport> ExecutePlanAsync(
        CleanupPlan plan,
        IProgress<(int Processed, int Total, string CurrentPath)>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);

        // Invariant 1: No file operation can run without an explicitly confirmed CleanupPlan
        if (!plan.IsConfirmedByUser)
        {
            throw new InvalidOperationException("Refusing to execute an unconfirmed CleanupPlan.");
        }

        // Invariant 2: Read-only or locked drives cannot be modified
        if (plan.TargetDrive.IsAnalyzeOnly && !plan.IsDryRun)
        {
            throw new InvalidOperationException("Target drive is read-only or locked (Analyze Only mode).");
        }

        var settings = await _settingsService.GetSettingsAsync(cancellationToken).ConfigureAwait(false);
        var excludedPrefixes = settings.GetExcludedPaths();

        // Invariant 3: PermanentDelete requires Settings toggle + typed confirmation + non-Caution risk
        if (plan.HasPermanentDeleteItems && !plan.IsDryRun)
        {
            if (!settings.AllowPermanentDelete)
            {
                throw new InvalidOperationException("Permanent delete is disabled in Settings.");
            }

            if (!string.Equals(plan.PermanentDeleteConfirmationText?.Trim(), CleanupPlan.RequiredPermanentDeleteToken, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Permanent delete confirmation token was not satisfied.");
            }
        }

        var results = new List<CleanupItemResult>(plan.Actions.Count);
        var abortedDuplicateGroups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var total = plan.Actions.Count;

        for (var i = 0; i < total; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var action = plan.Actions[i];
            progress?.Report((i + 1, total, action.FullPath));

            // Check if target drive is still connected before every item
            if (!_fileSystem.DirectoryExists(plan.TargetDrive.RootPath))
            {
                for (var rem = i; rem < total; rem++)
                {
                    var skipped = plan.Actions[rem];
                    results.Add(new CleanupItemResult(
                        skipped.FullPath,
                        skipped.SizeBytes,
                        skipped.ActionType,
                        CleanupItemOutcomeStatus.Skipped,
                        "Target drive disconnected mid-cleanup."));
                }

                break;
            }

            // Pre-flight check 1: Protected path policy & user exclusions
            if (_protectedPathPolicy.IsProtected(action.FullPath, out var protectReason))
            {
                results.Add(new CleanupItemResult(
                    action.FullPath,
                    action.SizeBytes,
                    action.ActionType,
                    CleanupItemOutcomeStatus.Skipped,
                    $"Rejected by ProtectedPathPolicy: {protectReason}"));
                continue;
            }

            if (IsExcludedBySettings(action.FullPath, excludedPrefixes))
            {
                results.Add(new CleanupItemResult(
                    action.FullPath,
                    action.SizeBytes,
                    action.ActionType,
                    CleanupItemOutcomeStatus.Skipped,
                    "Skipped because path is in current user exclusions."));
                continue;
            }

            // Pre-flight check 2: Duplicate keeper safeguard (ensure keeper still exists before removing duplicate)
            if (!string.IsNullOrWhiteSpace(action.DuplicateGroupId))
            {
                if (abortedDuplicateGroups.Contains(action.DuplicateGroupId))
                {
                    results.Add(new CleanupItemResult(
                        action.FullPath,
                        action.SizeBytes,
                        action.ActionType,
                        CleanupItemOutcomeStatus.Skipped,
                        "Skipped because duplicate group keeper check failed."));
                    continue;
                }

                if (string.IsNullOrWhiteSpace(action.KeeperPath) ||
                    string.Equals(action.FullPath, action.KeeperPath, StringComparison.OrdinalIgnoreCase))
                {
                    abortedDuplicateGroups.Add(action.DuplicateGroupId);
                    results.Add(new CleanupItemResult(
                        action.FullPath,
                        action.SizeBytes,
                        action.ActionType,
                        CleanupItemOutcomeStatus.Skipped,
                        "Skipped to preserve keeper copy in duplicate group."));
                    continue;
                }

                var keeperMeta = _fileSystem.GetFileMetadata(action.KeeperPath);
                if (!keeperMeta.Exists || keeperMeta.SizeBytes != action.SizeBytes)
                {
                    abortedDuplicateGroups.Add(action.DuplicateGroupId);
                    results.Add(new CleanupItemResult(
                        action.FullPath,
                        action.SizeBytes,
                        action.ActionType,
                        CleanupItemOutcomeStatus.Skipped,
                        "Aborted duplicate group because the designated keeper copy is missing or modified."));
                    continue;
                }
            }

            // Pre-flight check 3: Live file metadata verification (exists, not reparse point, size/mtime match, not locked)
            var meta = _fileSystem.GetFileMetadata(action.FullPath);
            if (!meta.Exists)
            {
                results.Add(new CleanupItemResult(
                    action.FullPath,
                    action.SizeBytes,
                    action.ActionType,
                    CleanupItemOutcomeStatus.Skipped,
                    "File no longer exists at original location."));
                continue;
            }

            if (meta.IsReparsePoint)
            {
                results.Add(new CleanupItemResult(
                    action.FullPath,
                    action.SizeBytes,
                    action.ActionType,
                    CleanupItemOutcomeStatus.Skipped,
                    "Skipped reparse point / symbolic link."));
                continue;
            }

            if (meta.SizeBytes != action.SizeBytes ||
                (action.ExpectedLastModifiedTicks > 0 && meta.LastModifiedTicks != action.ExpectedLastModifiedTicks))
            {
                results.Add(new CleanupItemResult(
                    action.FullPath,
                    action.SizeBytes,
                    action.ActionType,
                    CleanupItemOutcomeStatus.Skipped,
                    "Skipped because file size or modification timestamp changed since scan."));
                continue;
            }

            if (meta.IsLocked)
            {
                results.Add(new CleanupItemResult(
                    action.FullPath,
                    action.SizeBytes,
                    action.ActionType,
                    CleanupItemOutcomeStatus.Skipped,
                    "Skipped because file is currently locked / in use by another process."));
                continue;
            }

            // Dry-Run Preview Mode: touch nothing on disk
            if (plan.IsDryRun)
            {
                results.Add(new CleanupItemResult(
                    action.FullPath,
                    action.SizeBytes,
                    action.ActionType,
                    CleanupItemOutcomeStatus.Succeeded,
                    $"[Dry-Run] Would execute {action.ActionType} ({action.SizeBytes:N0} bytes)."));
                continue;
            }

            // Execute confirmed live action
            try
            {
                switch (action.ActionType)
                {
                    case CleanupActionType.MoveToRecycleBin:
                        _fileSystem.SendFileToRecycleBin(action.FullPath);
                        results.Add(new CleanupItemResult(
                            action.FullPath,
                            action.SizeBytes,
                            action.ActionType,
                            CleanupItemOutcomeStatus.Succeeded,
                            "Moved to Windows Recycle Bin."));
                        break;

                    case CleanupActionType.MoveToQuarantine:
                        var quarantineItemId = Guid.NewGuid();
                        var quarantineRoot = Path.Combine(plan.TargetDrive.RootPath, QuarantineFolderName);
                        var opFolder = Path.Combine(quarantineRoot, plan.OperationId.ToString("N"));
                        var safeDestName = $"{quarantineItemId:N}_{action.FileName}";
                        var quarantinePath = Path.Combine(opFolder, safeDestName);

                        EnsureSameVolume(action.FullPath, quarantinePath);
                        _fileSystem.MoveFileSameVolume(action.FullPath, quarantinePath, hideQuarantineRoot: true, quarantineRootPath: quarantineRoot);

                        var qItem = new QuarantineItem
                        {
                            Id = quarantineItemId,
                            OperationId = plan.OperationId,
                            OriginalPath = action.FullPath,
                            QuarantinePath = quarantinePath,
                            SizeBytes = action.SizeBytes,
                            VolumeId = plan.TargetDrive.VolumeId,
                            DriveRootPath = plan.TargetDrive.RootPath,
                            CreatedAtUtc = DateTimeOffset.UtcNow,
                            RuleId = action.RuleId,
                            Reason = action.Reason,
                            Status = QuarantineItemStatus.Quarantined
                        };

                        await _quarantineStore.AddQuarantineItemAsync(qItem, CancellationToken.None).ConfigureAwait(false);
                        results.Add(new CleanupItemResult(
                            action.FullPath,
                            action.SizeBytes,
                            action.ActionType,
                            CleanupItemOutcomeStatus.Succeeded,
                            "Moved to local drive Quarantine folder.",
                            QuarantinePath: quarantinePath));
                        break;

                    case CleanupActionType.PermanentDelete:
                        _fileSystem.PermanentlyDeleteFile(action.FullPath);
                        results.Add(new CleanupItemResult(
                            action.FullPath,
                            action.SizeBytes,
                            action.ActionType,
                            CleanupItemOutcomeStatus.Succeeded,
                            "Permanently deleted."));
                        break;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                results.Add(new CleanupItemResult(
                    action.FullPath,
                    action.SizeBytes,
                    action.ActionType,
                    CleanupItemOutcomeStatus.Failed,
                    $"Failed: {ex.Message}"));
            }
        }

        var report = new CleanupExecutionReport
        {
            OperationId = plan.OperationId,
            TargetDrive = plan.TargetDrive,
            IsDryRun = plan.IsDryRun,
            ExecutedAtUtc = DateTimeOffset.UtcNow,
            ItemResults = results
        };

        var primaryMode = plan.Actions.Count > 0
            ? plan.Actions[0].ActionType
            : CleanupActionType.MoveToRecycleBin;

        await _quarantineStore.AddCleanupOperationAsync(new CleanupOperationRecord
        {
            Id = report.OperationId,
            ExecutedAtUtc = report.ExecutedAtUtc,
            VolumeId = plan.TargetDrive.VolumeId,
            DriveLabel = plan.TargetDrive.Label,
            RootPath = plan.TargetDrive.RootPath,
            SucceededCount = report.SucceededCount,
            SkippedCount = report.SkippedCount,
            FailedCount = report.FailedCount,
            BytesReclaimed = report.BytesReclaimed,
            PrimaryMode = primaryMode,
            IsDryRun = report.IsDryRun
        }, CancellationToken.None).ConfigureAwait(false);

        return report;
    }

    public async Task<string> RestoreQuarantineItemAsync(
        Guid quarantineItemId,
        CancellationToken cancellationToken = default)
    {
        var item = await _quarantineStore.GetQuarantineItemAsync(quarantineItemId, cancellationToken).ConfigureAwait(false);
        if (item is null)
        {
            throw new InvalidOperationException("Quarantine item not found.");
        }

        if (item.Status != QuarantineItemStatus.Quarantined)
        {
            throw new InvalidOperationException($"Quarantine item is already {item.Status}.");
        }

        if (!_fileSystem.FileExists(item.QuarantinePath))
        {
            throw new FileNotFoundException("Quarantined file is missing from disk.", item.QuarantinePath);
        }

        var targetPath = item.OriginalPath;
        var parentDir = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrWhiteSpace(parentDir) && !_fileSystem.DirectoryExists(parentDir))
        {
            _fileSystem.CreateDirectory(parentDir);
        }

        // If the original path already exists, restore with a safe renamed copy ("file (restored).ext")
        if (_fileSystem.FileExists(targetPath))
        {
            var dir = parentDir ?? item.DriveRootPath;
            var nameNoExt = Path.GetFileNameWithoutExtension(targetPath);
            var ext = Path.GetExtension(targetPath);
            var counter = 1;
            do
            {
                var suffix = counter == 1 ? " (restored)" : $" (restored {counter})";
                targetPath = Path.Combine(dir, $"{nameNoExt}{suffix}{ext}");
                counter++;
            }
            while (_fileSystem.FileExists(targetPath));
        }

        EnsureSameVolume(item.QuarantinePath, targetPath);
        _fileSystem.MoveFileSameVolume(item.QuarantinePath, targetPath, hideQuarantineRoot: false, quarantineRootPath: string.Empty);

        await _quarantineStore.UpdateQuarantineItemStatusAsync(
            quarantineItemId,
            QuarantineItemStatus.Restored,
            cancellationToken).ConfigureAwait(false);

        return targetPath;
    }

    public async Task PurgeQuarantineItemAsync(
        Guid quarantineItemId,
        CancellationToken cancellationToken = default)
    {
        var item = await _quarantineStore.GetQuarantineItemAsync(quarantineItemId, cancellationToken).ConfigureAwait(false);
        if (item is null)
        {
            throw new InvalidOperationException("Quarantine item not found.");
        }

        if (_fileSystem.FileExists(item.QuarantinePath))
        {
            _fileSystem.PermanentlyDeleteFile(item.QuarantinePath);
        }

        await _quarantineStore.UpdateQuarantineItemStatusAsync(
            quarantineItemId,
            QuarantineItemStatus.Purged,
            cancellationToken).ConfigureAwait(false);
    }

    private static void EnsureSameVolume(string sourcePath, string destinationPath)
    {
        var rootA = Path.GetPathRoot(sourcePath)?.TrimEnd('\\', '/');
        var rootB = Path.GetPathRoot(destinationPath)?.TrimEnd('\\', '/');
        if (!string.IsNullOrWhiteSpace(rootA) &&
            !string.IsNullOrWhiteSpace(rootB) &&
            !string.Equals(rootA, rootB, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Cross-volume quarantine moves are strictly prohibited.");
        }
    }

    private static bool IsExcludedBySettings(string path, IReadOnlyList<string> excludedPrefixes)
    {
        var norm = path.Replace('/', '\\').TrimEnd('\\');
        foreach (var ex in excludedPrefixes)
        {
            var clean = ex.Replace('/', '\\').TrimEnd('\\');
            if (!string.IsNullOrWhiteSpace(clean) &&
                (norm.Equals(clean, StringComparison.OrdinalIgnoreCase) ||
                 norm.StartsWith(clean + "\\", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }
}

