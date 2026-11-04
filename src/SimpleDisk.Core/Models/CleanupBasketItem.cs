namespace SimpleDisk.Core.Models;

/// <summary>
/// Represents a file placed in the in-memory cleanup basket by the user for later review in Cleanup Assistant.
/// </summary>
public sealed record CleanupBasketItem(
    string FullPath,
    string FileName,
    string FolderPath,
    long SizeBytes,
    DateTime LastModifiedUtc,
    string SourceTag);

