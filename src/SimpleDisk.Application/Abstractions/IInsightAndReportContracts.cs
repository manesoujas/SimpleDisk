using SimpleDisk.Core.Analysis;
using SimpleDisk.Core.Duplicates;
using SimpleDisk.Core.Entities;
using SimpleDisk.Core.Insights;
using SimpleDisk.Core.Models;
using SimpleDisk.Core.Recommendations;

namespace SimpleDisk.Application.Abstractions;

public interface IScanSnapshotStore
{
    Task SaveSnapshotAsync(ScanSnapshotRecord snapshot, CancellationToken cancellationToken = default);

    Task<ScanSnapshotRecord?> GetSnapshotAsync(Guid scanId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ScanSnapshotRecord>> GetVolumeSnapshotsAsync(string volumeId, CancellationToken cancellationToken = default);
}

public interface IStorageInsightEngine
{
    IReadOnlyList<StorageInsight> GenerateInsights(
        ScanSession session,
        StorageAnalysisResult analysis,
        DuplicateScanResult? duplicates,
        IReadOnlyList<Recommendation> recommendations,
        IReadOnlyList<QuarantineItem> activeQuarantine,
        ScanComparisonReport? comparisonWithPrevious);

    StorageHealthReport ComputeHealthScore(
        DriveDescriptor drive,
        long totalScannedBytes,
        long safeJunkBytes,
        long duplicateWastedBytes);

    ScanComparisonReport CompareSnapshots(
        ScanSnapshotRecord earlier,
        ScanSnapshotRecord later);

    ScanSnapshotRecord CreateSnapshotRecord(
        ScanSession session,
        StorageAnalysisResult analysis);
}

public interface IReportExporter
{
    string GenerateHtmlReport(
        ScanSession session,
        StorageAnalysisResult analysis,
        DuplicateScanResult? duplicates,
        IReadOnlyList<Recommendation> recommendations,
        IReadOnlyList<CleanupOperationRecord> cleanupHistory,
        bool anonymizeUserPaths = true);

    string GenerateCsvReport(
        StorageAnalysisResult analysis,
        DuplicateScanResult? duplicates,
        IReadOnlyList<Recommendation> recommendations,
        bool anonymizeUserPaths = true);

    string AnonymizePath(string path, bool enabled = true);
}

