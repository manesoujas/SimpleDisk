using SimpleDisk.Application.Abstractions;

namespace SimpleDisk.Application.Services;

public sealed class DefaultFeatureGate : IFeatureGate
{
    public bool CanRemoveDuplicates => true;

    public bool CanExportReports => true;
}

