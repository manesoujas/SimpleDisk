using SimpleDisk.Core.Cleanup;
using SimpleDisk.Core.Entities;
using SimpleDisk.Core.Models;
using SimpleDisk.Core.Recommendations;

namespace SimpleDisk.Application.Abstractions;

public sealed record FileMetadataSnapshot(
    bool Exists,
    long SizeBytes,
    long LastModifiedTicks,
    bool IsReparsePoint,
    bool IsLocked);

/// <summary>
/// Abstraction over physical file system operations used by the cleanup engine and fault-injection tests.
/// </summary>
public interface IFileSystem
{
    bool DirectoryExists(string path);

    bool FileExists(string path);

    void CreateDirectory(string path);

    FileMetadataSnapshot GetFileMetadata(string path);

    void SendFileToRecycleBin(string path);

    void MoveFileSameVolume(string sourcePath, string destinationPath, bool hideQuarantineRoot, string quarantineRootPath);

    void PermanentlyDeleteFile(string path);
}

/// <summary>
/// Persistence port for quarantine records and cleanup operation history.
/// </summary>
public interface IQuarantineStore
{
    Task AddQuarantineItemAsync(QuarantineItem item, CancellationToken cancellationToken = default);

    Task UpdateQuarantineItemStatusAsync(Guid id, QuarantineItemStatus status, CancellationToken cancellationToken = default);

    Task<QuarantineItem?> GetQuarantineItemAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<QuarantineItem>> GetActiveQuarantineItemsAsync(CancellationToken cancellationToken = default);

    Task AddCleanupOperationAsync(CleanupOperationRecord record, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CleanupOperationRecord>> GetRecentOperationsAsync(int maxCount = 50, CancellationToken cancellationToken = default);

    Task ClearAllHistoryAndSettingsAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Single choke-point interface for building and executing confirmed cleanup plans, restoring quarantined files, and purging quarantine.
/// </summary>
public interface ICleanupExecutor
{
    CleanupPlan BuildPlan(
        DriveDescriptor targetDrive,
        IEnumerable<Recommendation> recommendations,
        IReadOnlySet<string> selectedPaths,
        bool isDryRun,
        bool usePermanentDelete = false);

    Task<CleanupExecutionReport> ExecutePlanAsync(
        CleanupPlan plan,
        IProgress<(int Processed, int Total, string CurrentPath)>? progress = null,
        CancellationToken cancellationToken = default);

    Task<string> RestoreQuarantineItemAsync(
        Guid quarantineItemId,
        CancellationToken cancellationToken = default);

    Task PurgeQuarantineItemAsync(
        Guid quarantineItemId,
        CancellationToken cancellationToken = default);
}

