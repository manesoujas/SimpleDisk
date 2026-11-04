using SimpleDisk.Core.Entities;

namespace SimpleDisk.Application.Abstractions;

/// <summary>
/// Persists and queries scan summary records in local storage.
/// </summary>
public interface IScanHistoryStore
{
    Task AddScanRecordAsync(ScanRecord record, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ScanRecord>> GetRecentScansAsync(int maxCount = 50, CancellationToken cancellationToken = default);

    Task<ScanRecord?> GetLatestScanAsync(CancellationToken cancellationToken = default);
}

