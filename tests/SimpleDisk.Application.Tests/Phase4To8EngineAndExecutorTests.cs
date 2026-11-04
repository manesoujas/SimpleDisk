using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Application.Recommendations;
using SimpleDisk.Application.Services;
using SimpleDisk.Core.Cleanup;
using SimpleDisk.Core.Duplicates;
using SimpleDisk.Core.Entities;
using SimpleDisk.Core.Enums;
using SimpleDisk.Core.Indexing;
using SimpleDisk.Core.Models;
using SimpleDisk.Core.Policies;
using SimpleDisk.Core.Recommendations;
using SimpleDisk.Infrastructure.Cleanup;
using SimpleDisk.Infrastructure.Duplicates;
using SimpleDisk.Infrastructure.Persistence;
using SimpleDisk.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace SimpleDisk.Application.Tests;

public sealed class Phase4To8EngineAndExecutorTests : IDisposable
{
    private readonly string _sandboxDir;
    private readonly string _dbPath;
    private readonly IDbContextFactory<SimpleDiskDbContext> _dbFactory;

    public Phase4To8EngineAndExecutorTests()
    {
        _sandboxDir = Path.Combine(Path.GetTempPath(), $"SimpleDisk_Tests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_sandboxDir);
        _dbPath = Path.Combine(_sandboxDir, "test_simpledisk.db");

        var options = new DbContextOptionsBuilder<SimpleDiskDbContext>()
            .UseSqlite($"Data Source={_dbPath}")
            .Options;

        _dbFactory = new SimpleTestDbContextFactory(options);
    }

    [Fact]
    public async Task DuplicateDetector_DetectsExactDuplicates_SkipsZeroByteAndDifferentContent_AndUsesCache()
    {
        var scanRoot = Path.Combine(_sandboxDir, "DupVolume");
        var docsDir = Path.Combine(scanRoot, "Documents");
        var downloadsDir = Path.Combine(scanRoot, "Downloads");
        Directory.CreateDirectory(docsDir);
        Directory.CreateDirectory(downloadsDir);

        var payloadA = Encoding.UTF8.GetBytes(new string('A', 4096));
        var payloadB = Encoding.UTF8.GetBytes(new string('B', 4096));

        var file1 = Path.Combine(docsDir, "Report.pdf");
        var file2 = Path.Combine(downloadsDir, "Report - Copy.pdf");
        var fileDifferent = Path.Combine(downloadsDir, "DifferentContentSameSize.pdf");
        var fileZero = Path.Combine(downloadsDir, "Empty.pdf");

        await File.WriteAllBytesAsync(file1, payloadA);
        await File.WriteAllBytesAsync(file2, payloadA);
        await File.WriteAllBytesAsync(fileDifferent, payloadB);
        await File.WriteAllBytesAsync(fileZero, []);

        var session = BuildSessionFromDirectory(scanRoot, DriveKind.Internal);
        var hashCache = new SqliteHashCacheStore(_dbFactory);
        using var detector = new DuplicateDetector(new ProtectedPathPolicy(), hashCache, NullLogger<DuplicateDetector>.Instance);

        var options = new DuplicateScanOptions(MinFileSizeBytes: 1024, VerifyFirstMatchByteByByte: true, UseHashCache: true);
        var firstRun = await detector.FindDuplicatesAsync(session, options);

        firstRun.Groups.Should().ContainSingle();
        var group = firstRun.Groups[0];
        group.Files.Should().HaveCount(2);
        group.WastedBytes.Should().Be(4096);
        group.SuggestedKeeper.FullPath.Should().Be(file1);
        firstRun.CacheHitsCount.Should().Be(0);

        // Second run should hit SQLite hash cache for both partial-hash matched files
        var secondRun = await detector.FindDuplicatesAsync(session, options);
        secondRun.Groups.Should().ContainSingle();
        secondRun.CacheHitsCount.Should().Be(2);
    }

    [Fact]
    public async Task RecommendationEngine_ProducesExplainableRules_NeverIncludesProtectedPaths_AndBrowserRuleOnlyTouchesCache()
    {
        var scanRoot = Path.Combine(_sandboxDir, "RecVolume");
        var browserCacheDir = Path.Combine(scanRoot, @"Users\Alice\AppData\Local\Google\Chrome\User Data\Default\Cache\Cache_Data");
        var browserCookiesDir = Path.Combine(scanRoot, @"Users\Alice\AppData\Local\Google\Chrome\User Data\Default\Network");
        var usbTrashDir = Path.Combine(scanRoot, ".Trashes");

        Directory.CreateDirectory(browserCacheDir);
        Directory.CreateDirectory(browserCookiesDir);
        Directory.CreateDirectory(usbTrashDir);

        var cacheFile = Path.Combine(browserCacheDir, "f_0001");
        var cookiesFile = Path.Combine(browserCookiesDir, "Cookies");
        var trashFile = Path.Combine(usbTrashDir, "deleted.mov");

        await File.WriteAllBytesAsync(cacheFile, new byte[2048]);
        await File.WriteAllBytesAsync(cookiesFile, new byte[2048]);
        await File.WriteAllBytesAsync(trashFile, new byte[4096]);

        var session = BuildSessionFromDirectory(scanRoot, DriveKind.Internal);

        // Also inject a simulated protected folder node into the tree to prove engine strips it
        var protectedNode = new FolderNode("Windows", @"C:\Windows", session.RootNode);
        protectedNode.AddFile(new FileRecord("secret.tmp", 8192, DateTime.UtcNow.Ticks, DateTime.UtcNow.Ticks, FileAttributes.Normal, session.Extensions.GetOrAddId(".tmp")));
        session.RootNode.AddSubfolder(protectedNode);
        session.RootNode.RecalculateAggregatesBottomUp();

        var settingsService = new SqliteSettingsService(_dbFactory, NullLogger<SqliteSettingsService>.Instance);
        var rules = new IRecommendationRule[]
        {
            new UserTempFilesRule(),
            new BrowserCacheRule(),
            new RemovableDriveJunkRule(),
            new DuplicateFilesRecommendationRule(),
            new CleanupBasketRecommendationRule()
        };

        var policy = new ProtectedPathPolicy();
        var engine = new RecommendationEngine(
            rules,
            policy,
            settingsService,
            new InMemoryCleanupBasket());

        var recommendations = await engine.EvaluateAsync(session);

        recommendations.Should().NotBeEmpty();
        foreach (var rec in recommendations)
        {
            rec.Reason.Should().NotBeNullOrWhiteSpace();
            rec.ImpactIfRemoved.Should().NotBeNullOrWhiteSpace();
            if (rec.Risk != RiskLevel.Safe)
            {
                rec.PreselectedByDefault.Should().BeFalse();
            }

            foreach (var f in rec.Files)
            {
                policy.IsProtected(f.FullPath).Should().BeFalse();
                f.FullPath.Should().NotEndWith("Cookies");
            }
        }

        recommendations.SelectMany(r => r.Files).Select(f => f.FullPath)
            .Should().Contain(cacheFile)
            .And.NotContain(cookiesFile);

        // Also verify RemovableDriveJunkRule on a Removable drive session
        var usbSession = BuildSessionFromDirectory(scanRoot, DriveKind.Removable);
        var usbRecs = await engine.EvaluateAsync(usbSession);
        usbRecs.SelectMany(r => r.Files).Select(f => f.FullPath)
            .Should().Contain(trashFile);
    }

    [Fact]
    public async Task SafeCleanupExecutor_EnforcesDryRun_KeeperSafeguard_PreFlightChecks_AndQuarantineRestoreWithConflict()
    {
        var fakeFs = new FakeMemoryFileSystem();
        var quarantineStore = new SqliteQuarantineStore(_dbFactory);
        var settingsService = new SqliteSettingsService(_dbFactory, NullLogger<SqliteSettingsService>.Instance);
        var policy = new ProtectedPathPolicy();
        var executor = new SafeCleanupExecutor(
            fakeFs,
            policy,
            quarantineStore,
            settingsService);

        var usbDrive = new DriveDescriptor
        {
            VolumeId = "USB-999",
            Label = "BackupUSB",
            RootPath = @"E:\",
            FileSystem = "exFAT",
            TotalBytes = 10_000_000,
            FreeBytes = 5_000_000,
            Kind = DriveKind.Removable,
            IsWritable = true,
            IsReadOnly = false,
            IsLocked = false,
            HasRecycleBin = false,
            SupportsHardLinks = false
        };

        var ticks = DateTime.UtcNow.Ticks;
        var keeperPath = @"E:\Photos\Vacation.jpg";
        var dupPath = @"E:\Photos\Vacation - Copy.jpg";
        var junkPath = @"E:\.Trashes\old.bin";

        fakeFs.AddFile(keeperPath, 5000, ticks);
        fakeFs.AddFile(dupPath, 5000, ticks);
        fakeFs.AddFile(junkPath, 2000, ticks);

        var recommendations = new List<Recommendation>
        {
            new(
                id: "rec-dup",
                ruleId: "rule.duplicates",
                title: "Duplicates",
                category: "Duplicates",
                risk: RiskLevel.Review,
                files:
                [
                    new RecommendationFileItem(dupPath, "Vacation - Copy.jpg", @"E:\Photos", 5000, new DateTime(ticks, DateTimeKind.Utc), "grp-1", keeperPath)
                ],
                reason: "Exact SHA-256 duplicate",
                impactIfRemoved: "Keeper remains at E:\\Photos\\Vacation.jpg",
                isReversible: true,
                suggestedAction: SuggestedCleanupAction.MoveToQuarantine),
            new(
                id: "rec-trash",
                ruleId: "rule.usb_junk",
                title: "USB Trash",
                category: "Removable Junk",
                risk: RiskLevel.Safe,
                files:
                [
                    new RecommendationFileItem(junkPath, "old.bin", @"E:\.Trashes", 2000, new DateTime(ticks, DateTimeKind.Utc))
                ],
                reason: "macOS .Trashes file",
                impactIfRemoved: "Frees space on USB drive",
                isReversible: true,
                suggestedAction: SuggestedCleanupAction.MoveToQuarantine,
                preselectedByDefault: true)
        };

        var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { dupPath, junkPath };

        // 1. Unconfirmed plan must throw
        var unconfirmedPlan = executor.BuildPlan(usbDrive, recommendations, selected, isDryRun: false);
        await FluentActions.Invoking(() => executor.ExecutePlanAsync(unconfirmedPlan))
            .Should().ThrowAsync<InvalidOperationException>();

        // 2. Dry-Run must not modify any file
        var dryRunPlan = executor.BuildPlan(usbDrive, recommendations, selected, isDryRun: true);
        dryRunPlan.ConfirmByUser();
        var dryReport = await executor.ExecutePlanAsync(dryRunPlan);
        dryReport.SucceededCount.Should().Be(2);
        fakeFs.FileExists(dupPath).Should().BeTrue();
        fakeFs.FileExists(junkPath).Should().BeTrue();

        // 3. Keeper safeguard: if keeper disappears mid-run, duplicate deletion is aborted!
        fakeFs.RemoveFile(keeperPath);
        var realPlan = executor.BuildPlan(usbDrive, recommendations, selected, isDryRun: false);
        realPlan.ConfirmByUser();
        var realReport = await executor.ExecutePlanAsync(realPlan);

        realReport.SucceededCount.Should().Be(1); // Only junkPath moved to quarantine
        realReport.SkippedCount.Should().Be(1);   // dupPath skipped because keeper vanished!
        fakeFs.FileExists(dupPath).Should().BeTrue("last remaining copy of duplicate group must never be lost");
        fakeFs.FileExists(junkPath).Should().BeFalse("junkPath was moved to same-volume quarantine");

        // 4. Restore from Quarantine with conflict handling
        var activeQuarantine = await quarantineStore.GetActiveQuarantineItemsAsync();
        activeQuarantine.Should().ContainSingle();
        var qItem = activeQuarantine[0];

        // Create a conflicting file at original path to test non-overwriting restore
        fakeFs.AddFile(junkPath, 999, ticks);
        var restoredPath = await executor.RestoreQuarantineItemAsync(qItem.Id);
        restoredPath.Should().NotBe(junkPath);
        restoredPath.Should().Contain("(restored)");
        fakeFs.FileExists(restoredPath).Should().BeTrue();
    }

    [Fact]
    public async Task StorageInsightEngine_And_ReportExporter_ProduceOfflineAnonymizedReports()
    {
        var scanRoot = Path.Combine(_sandboxDir, "InsightVol");
        Directory.CreateDirectory(scanRoot);
        var session = BuildSessionFromDirectory(scanRoot, DriveKind.Internal);
        var analyzer = new StorageAnalyzer();
        var analysis = await analyzer.AnalyzeAsync(session);

        var insightEngine = new StorageInsightEngine();
        var health = insightEngine.ComputeHealthScore(session.Drive, 100_000, 10_000, 5_000);
        health.OverallScore.Should().BeInRange(0, 100);
        health.FormulaExplanation.Should().NotBeNullOrWhiteSpace();

        var snap1 = insightEngine.CreateSnapshotRecord(session, analysis);
        var snap2 = new ScanSnapshotRecord
        {
            ScanId = Guid.NewGuid(),
            VolumeId = snap1.VolumeId,
            CapturedAtUtc = snap1.CapturedAtUtc.AddHours(2),
            TotalScannedBytes = snap1.TotalScannedBytes + 50_000,
            TopFoldersPayload = @"C:\Users\Alice\Videos|50000",
            CategoryTotalsPayload = "Video|50000"
        };

        var diff = insightEngine.CompareSnapshots(snap1, snap2);
        diff.TotalBytesDelta.Should().Be(50_000);

        var exporter = new ReportExporter();
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var samplePath = Path.Combine(userProfile, "Documents", "SecretProject", "spec.docx");
        var anonymized = exporter.AnonymizePath(samplePath, enabled: true);
        anonymized.Should().StartWith("%USERPROFILE%");

        var html = exporter.GenerateHtmlReport(session, analysis, null, [], [], anonymizeUserPaths: true);
        html.Should().Contain("<!DOCTYPE html>");
        html.Should().NotContain("http://");
        html.Should().NotContain("https://");
    }

    private static ScanSession BuildSessionFromDirectory(string rootPath, DriveKind kind)
    {
        var extTable = new ExtensionTable();
        var rootNode = new FolderNode(Path.GetFileName(rootPath), rootPath);

        void Populate(DirectoryInfo dir, FolderNode node)
        {
            foreach (var file in dir.GetFiles())
            {
                var extId = extTable.GetOrAddId(file.Extension);
                node.AddFile(new FileRecord(
                    file.Name,
                    file.Length,
                    file.LastWriteTimeUtc.Ticks,
                    file.LastAccessTimeUtc.Ticks,
                    file.Attributes,
                    extId));
            }

            foreach (var sub in dir.GetDirectories())
            {
                var child = new FolderNode(sub.Name, sub.FullName, node);
                node.AddSubfolder(child);
                Populate(sub, child);
            }
        }

        Populate(new DirectoryInfo(rootPath), rootNode);
        rootNode.RecalculateAggregatesBottomUp();

        var drive = new DriveDescriptor
        {
            VolumeId = "TEST-VOL",
            Label = "TestDrive",
            RootPath = rootPath,
            FileSystem = "NTFS",
            TotalBytes = 100_000_000,
            FreeBytes = 60_000_000,
            Kind = kind,
            IsWritable = true,
            IsReadOnly = false,
            IsLocked = false,
            HasRecycleBin = kind == DriveKind.Internal,
            SupportsHardLinks = false
        };

        var session = new ScanSession(Guid.NewGuid(), drive, DateTimeOffset.UtcNow, rootNode, extTable);
        session.Complete(ScanSessionStatus.Completed, [], DateTimeOffset.UtcNow);
        return session;
    }

    public void Dispose()
    {
        try
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (Directory.Exists(_sandboxDir))
            {
                Directory.Delete(_sandboxDir, recursive: true);
            }
        }
        catch
        {
            // Ignore temp cleanup locks
        }
    }

    private sealed class SimpleTestDbContextFactory(DbContextOptions<SimpleDiskDbContext> options)
        : IDbContextFactory<SimpleDiskDbContext>
    {
        public SimpleDiskDbContext CreateDbContext() => new(options);
    }

    private sealed class FakeMemoryFileSystem : IFileSystem
    {
        private readonly Dictionary<string, FileMetadataSnapshot> _files = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _dirs = new(StringComparer.OrdinalIgnoreCase);

        public void AddFile(string path, long sizeBytes, long ticks, bool locked = false, bool reparse = false)
        {
            _files[path] = new FileMetadataSnapshot(true, sizeBytes, ticks, reparse, locked);
            var root = Path.GetPathRoot(path);
            if (!string.IsNullOrWhiteSpace(root))
            {
                _dirs.Add(root);
            }

            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                _dirs.Add(dir);
            }
        }

        public void RemoveFile(string path) => _files.Remove(path);

        public bool DirectoryExists(string path) => _dirs.Contains(path);

        public bool FileExists(string path) => _files.ContainsKey(path);

        public void CreateDirectory(string path) => _dirs.Add(path);

        public FileMetadataSnapshot GetFileMetadata(string path) =>
            _files.TryGetValue(path, out var meta)
                ? meta
                : new FileMetadataSnapshot(false, 0, 0, false, false);

        public void SendFileToRecycleBin(string path)
        {
            if (!_files.Remove(path))
            {
                throw new FileNotFoundException("File not found in FakeMemoryFileSystem", path);
            }
        }

        public void MoveFileSameVolume(string sourcePath, string destinationPath, bool hideQuarantineRoot, string quarantineRootPath)
        {
            if (!_files.TryGetValue(sourcePath, out var meta))
            {
                throw new FileNotFoundException("Source file missing", sourcePath);
            }

            _files.Remove(sourcePath);
            _files[destinationPath] = meta;
            if (!string.IsNullOrWhiteSpace(quarantineRootPath))
            {
                _dirs.Add(quarantineRootPath);
            }
        }

        public void PermanentlyDeleteFile(string path)
        {
            _files.Remove(path);
        }
    }
}
