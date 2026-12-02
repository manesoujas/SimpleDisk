using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Enumeration;
using Microsoft.Extensions.Logging;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Application.Models;
using SimpleDisk.Application.Services;
using SimpleDisk.Core.Entities;
using SimpleDisk.Core.Enums;
using SimpleDisk.Core.Indexing;
using SimpleDisk.Core.Models;

namespace SimpleDisk.Infrastructure.Scanning;

/// <summary>
/// High-throughput, read-only drive scanner built on <see cref="FileSystemEnumerator{TResult}"/>
/// with bounded subtree parallelism, reparse-point skipping, and mid-scan disconnect recovery.
/// </summary>
public sealed class FileSystemScanner : IScanService
{
    private readonly IScanHistoryStore _historyStore;
    private readonly ILogger<FileSystemScanner> _logger;
    private readonly Func<string, bool> _driveConnectedProbe;
    private readonly object _stateLock = new();
    private CancellationTokenSource? _activeScanCts;

    public FileSystemScanner(
        IScanHistoryStore historyStore,
        ILogger<FileSystemScanner> logger,
        Func<string, bool>? driveConnectedProbe = null)
    {
        _historyStore = historyStore ?? throw new ArgumentNullException(nameof(historyStore));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _driveConnectedProbe = driveConnectedProbe ?? Directory.Exists;
    }

    public ScanSession? LatestSession { get; private set; }

    public bool IsScanning { get; private set; }

    public event EventHandler<ScanSession>? ScanCompleted;

    public void CancelCurrentScan()
    {
        lock (_stateLock)
        {
            _activeScanCts?.Cancel();
        }
    }

    public async Task<ScanSession> StartScanAsync(
        DriveDescriptor drive,
        IProgress<ScanProgressDto>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(drive);

        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        lock (_stateLock)
        {
            if (IsScanning)
            {
                throw new InvalidOperationException("A drive scan is already in progress.");
            }

            IsScanning = true;
            _activeScanCts = linkedCts;
        }

        var startedAtUtc = DateTimeOffset.UtcNow;
        var stopwatch = Stopwatch.StartNew();
        var rootName = string.IsNullOrWhiteSpace(drive.DriveLetter) ? drive.RootPath : drive.DriveLetter;
        var rootNode = new FolderNode(rootName, drive.RootPath, parent: null, DateTime.UtcNow.Ticks);
        var extensions = new ExtensionTable();
        var session = new ScanSession(Guid.NewGuid(), drive, startedAtUtc, rootNode, extensions);
        var errors = new ConcurrentQueue<ScanErrorEntry>();

        var throttledProgress = progress is not null
            ? new ThrottledProgress<ScanProgressDto>(progress)
            : null;

        var context = new ScanExecutionContext(
            Drive: drive,
            Extensions: extensions,
            Errors: errors,
            Stopwatch: stopwatch,
            Progress: throttledProgress,
            DriveConnectedProbe: _driveConnectedProbe,
            InternalCts: linkedCts);

        _logger.LogInformation(
            "Starting read-only scan {SessionId} on volume {VolumeId} ({DriveKind}, {FileSystem}).",
            session.Id,
            drive.VolumeId,
            drive.Kind,
            drive.FileSystem);

        var finalStatus = ScanSessionStatus.Completed;

        try
        {
            await Task.Run(async () =>
            {
                if (!context.CheckDriveConnected())
                {
                    finalStatus = ScanSessionStatus.DriveDisconnected;
                    return;
                }

                var topSubfolders = EnumerateSingleFolder(rootNode, context, linkedCts.Token);

                var maxParallelism = DetermineMaxParallelism(drive);
                var parallelOptions = new ParallelOptions
                {
                    MaxDegreeOfParallelism = maxParallelism,
                    CancellationToken = linkedCts.Token
                };

                await Parallel.ForEachAsync(topSubfolders, parallelOptions, (topFolder, workerToken) =>
                {
                    ScanSubtreeIteratively(topFolder, context, workerToken);
                    return ValueTask.CompletedTask;
                }).ConfigureAwait(false);
            }, linkedCts.Token).ConfigureAwait(false);

            if (context.IsDriveDisconnected)
            {
                finalStatus = ScanSessionStatus.DriveDisconnected;
            }
        }
        catch (OperationCanceledException)
        {
            finalStatus = context.IsDriveDisconnected || !context.CheckDriveConnected()
                ? ScanSessionStatus.DriveDisconnected
                : ScanSessionStatus.Cancelled;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            finalStatus = !context.CheckDriveConnected()
                ? ScanSessionStatus.DriveDisconnected
                : ScanSessionStatus.Failed;
            context.RecordError(drive.RootPath, "RootScanError", ex.Message);
        }
        finally
        {
            stopwatch.Stop();
            var endedAtUtc = DateTimeOffset.UtcNow;
            var errorList = errors.ToArray();

            session.Complete(finalStatus, errorList, endedAtUtc);

            throttledProgress?.Report(new ScanProgressDto(
                FilesScanned: session.FilesScanned,
                FoldersScanned: session.FoldersScanned,
                BytesSeen: session.TotalBytesScanned,
                CurrentFolder: drive.RootPath,
                Elapsed: stopwatch.Elapsed,
                ErrorsCount: errorList.Length));
            throttledProgress?.Flush();

            lock (_stateLock)
            {
                IsScanning = false;
                _activeScanCts = null;
                LatestSession = session;
            }
        }

        await PersistSummarySafelyAsync(session, stopwatch.ElapsedMilliseconds).ConfigureAwait(false);

        var errorCategories = session.Errors
            .GroupBy(e => e.Category)
            .Select(g => $"{g.Key}:{g.Count()}")
            .ToArray();

        _logger.LogInformation(
            "Scan {SessionId} finished with status {Status} in {ElapsedMs} ms (Files={Files}, Folders={Folders}, Bytes={Bytes}, Errors={ErrorCount} [{ErrorBreakdown}]).",
            session.Id,
            session.Status,
            stopwatch.ElapsedMilliseconds,
            session.FilesScanned,
            session.FoldersScanned,
            session.TotalBytesScanned,
            session.Errors.Count,
            string.Join(", ", errorCategories));

        ScanCompleted?.Invoke(this, session);
        return session;
    }

    private async Task PersistSummarySafelyAsync(ScanSession session, long durationMs)
    {
        try
        {
            var record = new ScanRecord
            {
                Id = session.Id,
                VolumeId = session.Drive.VolumeId,
                DriveLabel = session.Drive.Label,
                RootPath = session.Drive.RootPath,
                FileSystem = session.Drive.FileSystem,
                StartedAtUtc = session.StartedAtUtc,
                DurationMs = durationMs,
                TotalFiles = session.FilesScanned,
                TotalFolders = session.FoldersScanned,
                TotalBytes = session.TotalBytesScanned,
                UsedBytesAtScan = session.Drive.UsedBytes,
                FreeBytesAtScan = session.Drive.FreeBytes,
                Status = session.Status,
                ErrorCount = session.Errors.Count
            };

            await _historyStore.AddScanRecordAsync(record, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to persist scan summary for session {SessionId}.", session.Id);
        }
    }

    internal static int DetermineMaxParallelism(DriveDescriptor drive)
    {
        ArgumentNullException.ThrowIfNull(drive);

        if (drive.Kind is DriveKind.Removable or DriveKind.External or DriveKind.Network or DriveKind.Optical)
        {
            return 2;
        }

        return drive.BusKind switch
        {
            StorageBusKind.Usb or StorageBusKind.Sd or StorageBusKind.Network or StorageBusKind.Optical => 2,
            StorageBusKind.Nvme => Math.Clamp(Environment.ProcessorCount, 4, 8),
            StorageBusKind.Sata => Math.Clamp(Environment.ProcessorCount / 2, 2, 4),
            _ => Math.Clamp(Environment.ProcessorCount / 2, 2, 6)
        };
    }

    private static void ScanSubtreeIteratively(
        FolderNode subtreeRoot,
        ScanExecutionContext context,
        CancellationToken cancellationToken)
    {
        var stack = new Stack<FolderNode>();
        stack.Push(subtreeRoot);

        while (stack.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (context.IsDriveDisconnected)
            {
                return;
            }

            var current = stack.Pop();
            var children = EnumerateSingleFolder(current, context, cancellationToken);

            for (var i = children.Count - 1; i >= 0; i--)
            {
                stack.Push(children[i]);
            }
        }
    }

    private static List<FolderNode> EnumerateSingleFolder(
        FolderNode folder,
        ScanExecutionContext context,
        CancellationToken cancellationToken)
    {
        var discoveredSubfolders = new List<FolderNode>();
        context.IncrementFolders(folder.FullPath);

        try
        {
            using var enumerator = new DirectFolderEntryEnumerator(folder.FullPath, context);
            while (enumerator.MoveNext())
            {
                cancellationToken.ThrowIfCancellationRequested();

                var item = enumerator.Current;

                // Never follow or index reparse points / symlinks / junctions
                if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    continue;
                }

                if (item.IsDirectory)
                {
                    var childPath = Path.Combine(folder.FullPath, item.Name);
                    var childNode = new FolderNode(item.Name, childPath, folder, item.LastModifiedTicks);
                    folder.AddSubfolder(childNode);
                    discoveredSubfolders.Add(childNode);
                }
                else
                {
                    var extId = context.Extensions.GetOrAddId(item.Name);
                    var fileRecord = new FileRecord(
                        Name: item.Name,
                        SizeBytes: item.SizeBytes,
                        LastModifiedTicks: item.LastModifiedTicks,
                        LastAccessedTicks: item.LastAccessedTicks,
                        Attributes: item.Attributes,
                        ExtensionId: extId);

                    folder.AddFile(in fileRecord);
                    context.AddFileStats(item.SizeBytes, folder.FullPath);
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (UnauthorizedAccessException ex)
        {
            context.RecordError(folder.FullPath, "AccessDenied", ex.Message);
        }
        catch (DirectoryNotFoundException ex)
        {
            if (!context.CheckDriveConnected())
            {
                context.MarkDriveDisconnected(folder.FullPath, ex.Message);
            }
            else
            {
                context.RecordError(folder.FullPath, "DirectoryNotFound", ex.Message);
            }
        }
        catch (PathTooLongException ex)
        {
            context.RecordError(folder.FullPath, "PathTooLong", ex.Message);
        }
        catch (IOException ex)
        {
            if (!context.CheckDriveConnected())
            {
                context.MarkDriveDisconnected(folder.FullPath, ex.Message);
            }
            else
            {
                context.RecordError(folder.FullPath, "IOError", ex.Message);
            }
        }

        return discoveredSubfolders;
    }

    private readonly record struct RawEntry(
        string Name,
        long SizeBytes,
        long LastModifiedTicks,
        long LastAccessedTicks,
        FileAttributes Attributes,
        bool IsDirectory);

    private sealed class DirectFolderEntryEnumerator : FileSystemEnumerator<RawEntry>
    {
        private static readonly EnumerationOptions DirectOptions = new()
        {
            RecurseSubdirectories = false,
            IgnoreInaccessible = false,
            ReturnSpecialDirectories = false,
            AttributesToSkip = 0
        };

        private readonly string _directoryPath;
        private readonly ScanExecutionContext _context;

        public DirectFolderEntryEnumerator(string directoryPath, ScanExecutionContext context)
            : base(directoryPath, DirectOptions)
        {
            _directoryPath = directoryPath;
            _context = context;
        }

        protected override RawEntry TransformEntry(ref FileSystemEntry entry)
        {
            return new RawEntry(
                Name: entry.FileName.ToString(),
                SizeBytes: entry.IsDirectory ? 0L : entry.Length,
                LastModifiedTicks: entry.LastWriteTimeUtc.Ticks,
                LastAccessedTicks: entry.LastAccessTimeUtc.Ticks,
                Attributes: entry.Attributes,
                IsDirectory: entry.IsDirectory);
        }

        protected override bool ShouldIncludeEntry(ref FileSystemEntry entry)
        {
            // Skip reparse points / symlinks immediately at the Win32 FIND_DATA level
            return (entry.Attributes & FileAttributes.ReparsePoint) == 0;
        }

        protected override bool ContinueOnError(int error)
        {
            // Win32 ERROR_ACCESS_DENIED = 5
            if (error == 5)
            {
                _context.RecordError(_directoryPath, "AccessDenied", $"Win32 access denied (code {error}).");
                return true;
            }

            if (!_context.CheckDriveConnected())
            {
                _context.MarkDriveDisconnected(_directoryPath, $"Drive disconnected during enumeration (Win32 error {error}).");
                return false;
            }

            _context.RecordError(_directoryPath, "EnumerationError", $"Win32 enumeration error (code {error}).");
            return true;
        }
    }

    private sealed class ScanExecutionContext
    {
        private long _filesScanned;
        private long _foldersScanned;
        private long _bytesSeen;
        private int _errorsCount;
        private int _driveDisconnected;

        public ScanExecutionContext(
            DriveDescriptor Drive,
            ExtensionTable Extensions,
            ConcurrentQueue<ScanErrorEntry> Errors,
            Stopwatch Stopwatch,
            ThrottledProgress<ScanProgressDto>? Progress,
            Func<string, bool> DriveConnectedProbe,
            CancellationTokenSource InternalCts)
        {
            this.Drive = Drive;
            this.Extensions = Extensions;
            this.Errors = Errors;
            this.Stopwatch = Stopwatch;
            this.Progress = Progress;
            this.DriveConnectedProbe = DriveConnectedProbe;
            this.InternalCts = InternalCts;
        }

        public DriveDescriptor Drive { get; }

        public ExtensionTable Extensions { get; }

        public ConcurrentQueue<ScanErrorEntry> Errors { get; }

        public Stopwatch Stopwatch { get; }

        public ThrottledProgress<ScanProgressDto>? Progress { get; }

        public Func<string, bool> DriveConnectedProbe { get; }

        public CancellationTokenSource InternalCts { get; }

        public bool IsDriveDisconnected => Volatile.Read(ref _driveDisconnected) != 0;

        public bool CheckDriveConnected()
        {
            try
            {
                return DriveConnectedProbe(Drive.RootPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }

        public void MarkDriveDisconnected(string currentPath, string message)
        {
            if (Interlocked.Exchange(ref _driveDisconnected, 1) == 0)
            {
                RecordError(currentPath, "DriveDisconnected", message);
                try
                {
                    InternalCts.Cancel();
                }
                catch (ObjectDisposedException)
                {
                    // Ignore if already disposed
                }
            }
        }

        public void IncrementFolders(string currentFolder)
        {
            var folders = Interlocked.Increment(ref _foldersScanned);
            if ((folders & 0x1F) == 0 && !CheckDriveConnected())
            {
                MarkDriveDisconnected(currentFolder, "Drive root became unavailable during scan.");
                return;
            }

            ReportProgress(currentFolder);
        }

        public void AddFileStats(long sizeBytes, string currentFolder)
        {
            var files = Interlocked.Increment(ref _filesScanned);
            Interlocked.Add(ref _bytesSeen, sizeBytes);

            if ((files & 0x3F) == 0)
            {
                ReportProgress(currentFolder);
            }
        }

        public void RecordError(string path, string category, string message)
        {
            Errors.Enqueue(new ScanErrorEntry(path, category, message, DateTimeOffset.UtcNow));
            Interlocked.Increment(ref _errorsCount);
        }

        private void ReportProgress(string currentFolder)
        {
            Progress?.Report(new ScanProgressDto(
                FilesScanned: Volatile.Read(ref _filesScanned),
                FoldersScanned: Volatile.Read(ref _foldersScanned),
                BytesSeen: Volatile.Read(ref _bytesSeen),
                CurrentFolder: currentFolder,
                Elapsed: Stopwatch.Elapsed,
                ErrorsCount: Volatile.Read(ref _errorsCount)));
        }
    }
}

