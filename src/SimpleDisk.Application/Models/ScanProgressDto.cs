namespace SimpleDisk.Application.Models;

/// <summary>
/// Real-time progress snapshot emitted during a drive scan.
/// </summary>
public sealed record ScanProgressDto(
    long FilesScanned,
    long FoldersScanned,
    long BytesSeen,
    string CurrentFolder,
    TimeSpan Elapsed,
    int ErrorsCount);

