namespace SimpleDisk.Presentation.ViewModels;

/// <summary>
/// Represents a summary metric card displayed on the Dashboard.
/// </summary>
public sealed record DashboardMetricCard(
    string Label,
    string Value,
    string Subtitle,
    string StatusTag);

