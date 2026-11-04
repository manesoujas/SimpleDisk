namespace SimpleDisk.Core.Models;

/// <summary>
/// Represents a non-fatal error encountered on a specific path during scanning.
/// </summary>
public sealed record ScanErrorEntry(
    string Path,
    string Category,
    string Message,
    DateTimeOffset OccurredAtUtc);

