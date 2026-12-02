namespace SimpleDisk.Application.Abstractions;

/// <summary>
/// Feature gating port for isolating future Pro tier capabilities without licensing code in v1.
/// </summary>
public interface IFeatureGate
{
    bool CanRemoveDuplicates { get; }

    bool CanExportReports { get; }
}

