using System.Diagnostics;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SimpleDisk.Application.Abstractions;
using SimpleDisk.Application.Services;
using SimpleDisk.Core.Enums;
using SimpleDisk.Core.Models;
using SimpleDisk.Infrastructure;
using SimpleDisk.Infrastructure.Drives;
using SimpleDisk.Infrastructure.Scanning;

namespace SimpleDisk.Application.Tests;

public sealed class DriveAndScannerTests
{
    [Fact]
    public void DriveCapabilityMapper_ShouldMapInternalRemovableExternalAndLockedCapabilitiesCorrectly()
    {
        // 1. Internal NTFS drive
        var internalMeta = new Win32VolumeInterop.VolumeMetadata(
            SerialNumberHex: "1A2B-3C4D",
            VolumeName: "OS",
            FileSystemName: "NTFS",
            FileSystemFlags: Win32VolumeInterop.FileSupportsHardLinks,
            LastWin32Error: 0,
            Succeeded: true);

        var internalDrive = DriveCapabilityMapper.Map(new DriveCapabilityMapper.RawDriveSnapshot(
            RootPath: @"C:\",
            DriveType: DriveType.Fixed,
            IsReady: true,
            FallbackLabel: "OS",
            FallbackFileSystem: "NTFS",
            TotalBytes: 500_000_000_000L,
            FreeBytes: 200_000_000_000L,
            HasRecycleBinFolderOnDisk: true,
            VolumeMetadata: internalMeta));

        internalDrive.Kind.Should().Be(DriveKind.Internal);
        internalDrive.IsWritable.Should().BeTrue();
        internalDrive.HasRecycleBin.Should().BeTrue();
        internalDrive.SupportsHardLinks.Should().BeTrue();
        internalDrive.IsAnalyzeOnly.Should().BeFalse();

        // 2. Removable USB drive (exFAT, no Recycle Bin, no hard links)
        var usbMeta = new Win32VolumeInterop.VolumeMetadata(
            SerialNumberHex: "9F8E-7D6C",
            VolumeName: "USB_STICK",
            FileSystemName: "exFAT",
            FileSystemFlags: 0,
            LastWin32Error: 0,
            Succeeded: true);

        var usbDrive = DriveCapabilityMapper.Map(new DriveCapabilityMapper.RawDriveSnapshot(
            RootPath: @"E:\",
            DriveType: DriveType.Removable,
            IsReady: true,
            FallbackLabel: "USB_STICK",
            FallbackFileSystem: "exFAT",
            TotalBytes: 64_000_000_000L,
            FreeBytes: 16_000_000_000L,
            HasRecycleBinFolderOnDisk: false,
            VolumeMetadata: usbMeta));

        usbDrive.Kind.Should().Be(DriveKind.Removable);
        usbDrive.HasRecycleBin.Should().BeFalse();
        usbDrive.SupportsHardLinks.Should().BeFalse();
        usbDrive.IsWritable.Should().BeTrue();

        // 3. External USB HDD reporting DriveType.Fixed with exFAT
        var externalDrive = DriveCapabilityMapper.Map(new DriveCapabilityMapper.RawDriveSnapshot(
            RootPath: @"F:\",
            DriveType: DriveType.Fixed,
            IsReady: true,
            FallbackLabel: "Elements",
            FallbackFileSystem: "exFAT",
            TotalBytes: 2_000_000_000_000L,
            FreeBytes: 500_000_000_000L,
            HasRecycleBinFolderOnDisk: false,
            VolumeMetadata: usbMeta));

        externalDrive.Kind.Should().Be(DriveKind.External);
        externalDrive.HasRecycleBin.Should().BeFalse();

        // 4. BitLocker-locked volume
        var lockedMeta = new Win32VolumeInterop.VolumeMetadata(
            SerialNumberHex: "0000-0000",
            VolumeName: string.Empty,
            FileSystemName: string.Empty,
            FileSystemFlags: 0,
            LastWin32Error: Win32VolumeInterop.ErrorFveLockedVolume,
            Succeeded: false);

        var lockedDrive = DriveCapabilityMapper.Map(new DriveCapabilityMapper.RawDriveSnapshot(
            RootPath: @"G:\",
            DriveType: DriveType.Fixed,
            IsReady: false,
            FallbackLabel: string.Empty,
            FallbackFileSystem: string.Empty,
            TotalBytes: 0,
            FreeBytes: 0,
            HasRecycleBinFolderOnDisk: false,
            VolumeMetadata: lockedMeta));

        lockedDrive.IsLocked.Should().BeTrue();
        lockedDrive.IsWritable.Should().BeFalse();
        lockedDrive.IsAnalyzeOnly.Should().BeTrue();
    }

    [Fact]
    public async Task FileSystemScanner_ShouldIndexFilesAccurately_SkipReparsePoints_AndPersistSummary()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"simpledisk_scan_{Guid.NewGuid():N}");
        var tempDb = Path.Combine(Path.GetTempPath(), $"simpledisk_scandb_{Guid.NewGuid():N}.db");

        try
        {
            Directory.CreateDirectory(tempDir);
            var subA = Path.Combine(tempDir, "FolderA");
            var subB = Path.Combine(tempDir, "FolderB");
            var nestedB = Path.Combine(subB, "Nested");
            Directory.CreateDirectory(subA);
            Directory.CreateDirectory(nestedB);

            await File.WriteAllBytesAsync(Path.Combine(tempDir, "root.bin"), new byte[1024]);
            await File.WriteAllBytesAsync(Path.Combine(subA, "a1.txt"), new byte[2048]);
            await File.WriteAllBytesAsync(Path.Combine(subA, "a2.txt"), new byte[4096]);
            await File.WriteAllBytesAsync(Path.Combine(nestedB, "b1.log"), new byte[512]);

            // Create a directory junction pointing back to subA to verify reparse points are skipped (no loop/double count)
            var junctionPath = Path.Combine(subB, "JunctionToA");
            using (var proc = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{junctionPath}\" \"{subA}\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false
            }))
            {
                if (proc is not null)
                {
                    await proc.WaitForExitAsync();
                }
            }

            await using var provider = BuildServiceProvider(tempDb);
            var scanner = provider.GetRequiredService<IScanService>();
            var historyStore = provider.GetRequiredService<IScanHistoryStore>();

            var drive = CreateSandboxDriveDescriptor(tempDir);
            var session = await scanner.StartScanAsync(drive);

            session.Status.Should().Be(ScanSessionStatus.Completed);
            session.FilesScanned.Should().Be(4);
            session.TotalBytesScanned.Should().Be(1024 + 2048 + 4096 + 512);
            session.RootNode.TotalBytes.Should().Be(7680);

            var persisted = await historyStore.GetLatestScanAsync();
            persisted.Should().NotBeNull();
            persisted!.Id.Should().Be(session.Id);
            persisted.TotalFiles.Should().Be(4);
            persisted.TotalBytes.Should().Be(7680);
            persisted.Status.Should().Be(ScanSessionStatus.Completed);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            var junctionPath = Path.Combine(tempDir, "FolderB", "JunctionToA");
            if (Directory.Exists(junctionPath))
            {
                Directory.Delete(junctionPath, recursive: false);
            }

            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }

            if (File.Exists(tempDb))
            {
                File.Delete(tempDb);
            }
        }
    }

    [Fact]
    public async Task FileSystemScanner_ShouldMarkDriveDisconnected_WhenDriveDisappearsMidScan()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"simpledisk_disc_{Guid.NewGuid():N}");
        var tempDb = Path.Combine(Path.GetTempPath(), $"simpledisk_discdb_{Guid.NewGuid():N}.db");

        try
        {
            Directory.CreateDirectory(tempDir);
            for (var i = 0; i < 40; i++)
            {
                var folder = Path.Combine(tempDir, $"Sub_{i:D2}");
                Directory.CreateDirectory(folder);
                await File.WriteAllBytesAsync(Path.Combine(folder, "data.bin"), new byte[256]);
            }

            await using var provider = BuildServiceProvider(tempDb);
            var historyStore = provider.GetRequiredService<IScanHistoryStore>();

            var probeCalls = 0;
            var scanner = new FileSystemScanner(
                historyStore,
                NullLogger<FileSystemScanner>.Instance,
                driveConnectedProbe: _ => Interlocked.Increment(ref probeCalls) <= 1);

            var drive = CreateSandboxDriveDescriptor(tempDir);
            var session = await scanner.StartScanAsync(drive);

            session.Status.Should().Be(ScanSessionStatus.DriveDisconnected);
            session.IsPartial.Should().BeTrue();

            var latestRecord = await historyStore.GetLatestScanAsync();
            latestRecord.Should().NotBeNull();
            latestRecord!.Status.Should().Be(ScanSessionStatus.DriveDisconnected);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            var junctionPath = Path.Combine(tempDir, "FolderB", "JunctionToA");
            if (Directory.Exists(junctionPath))
            {
                Directory.Delete(junctionPath, recursive: false);
            }

            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }

            if (File.Exists(tempDb))
            {
                File.Delete(tempDb);
            }
        }
    }

    [Fact]
    public async Task FileSystemScanner_ShouldHonorCancellation_AndPreservePartialResults()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"simpledisk_cancel_{Guid.NewGuid():N}");
        var tempDb = Path.Combine(Path.GetTempPath(), $"simpledisk_canceldb_{Guid.NewGuid():N}.db");

        try
        {
            Directory.CreateDirectory(tempDir);
            await File.WriteAllBytesAsync(Path.Combine(tempDir, "file1.bin"), new byte[512]);

            await using var provider = BuildServiceProvider(tempDb);
            var scanner = provider.GetRequiredService<IScanService>();
            var historyStore = provider.GetRequiredService<IScanHistoryStore>();

            using var cts = new CancellationTokenSource();
            await cts.CancelAsync();

            var drive = CreateSandboxDriveDescriptor(tempDir);
            var session = await scanner.StartScanAsync(drive, cancellationToken: cts.Token);

            session.Status.Should().Be(ScanSessionStatus.Cancelled);
            session.IsPartial.Should().BeTrue();

            var latestRecord = await historyStore.GetLatestScanAsync();
            latestRecord.Should().NotBeNull();
            latestRecord!.Status.Should().Be(ScanSessionStatus.Cancelled);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            var junctionPath = Path.Combine(tempDir, "FolderB", "JunctionToA");
            if (Directory.Exists(junctionPath))
            {
                Directory.Delete(junctionPath, recursive: false);
            }

            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }

            if (File.Exists(tempDb))
            {
                File.Delete(tempDb);
            }
        }
    }

    [Fact]
    public void ThrottledProgress_ShouldThrottleRapidUpdates_AndFlushFinalValue()
    {
        var received = new List<int>();
        var fakeTime = new ManualTimeProvider();
        var sut = new ThrottledProgress<int>(
            value => received.Add(value),
            minInterval: TimeSpan.FromMilliseconds(100),
            timeProvider: fakeTime);

        sut.Report(1); // Immediate first report
        fakeTime.Advance(TimeSpan.FromMilliseconds(20));
        sut.Report(2); // Throttled
        fakeTime.Advance(TimeSpan.FromMilliseconds(30));
        sut.Report(3); // Throttled
        fakeTime.Advance(TimeSpan.FromMilliseconds(60)); // Total 110ms >= 100ms
        sut.Report(4); // Delivered
        fakeTime.Advance(TimeSpan.FromMilliseconds(10));
        sut.Report(5); // Throttled until Flush()
        sut.Flush();

        received.Should().Equal(1, 4, 5);
    }

    private static DriveDescriptor CreateSandboxDriveDescriptor(string rootPath)
    {
        return new DriveDescriptor
        {
            VolumeId = "TEST-1234",
            Label = "Sandbox",
            RootPath = rootPath,
            FileSystem = "NTFS",
            TotalBytes = 10_000_000_000L,
            FreeBytes = 5_000_000_000L,
            Kind = DriveKind.Removable,
            IsWritable = true,
            IsReadOnly = false,
            IsLocked = false,
            HasRecycleBin = false,
            SupportsHardLinks = true
        };
    }

    private static ServiceProvider BuildServiceProvider(string databasePath)
    {
        var services = new ServiceCollection();
        services.AddSingleton(typeof(Microsoft.Extensions.Logging.ILogger<>), typeof(NullLogger<>));
        services.AddApplication();
        services.AddInfrastructure(customDatabasePath: databasePath);
        return services.BuildServiceProvider();
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private long _currentTicks = Stopwatch.Frequency;

        public override long TimestampFrequency => Stopwatch.Frequency;

        public override long GetTimestamp() => _currentTicks;

        public void Advance(TimeSpan delta)
        {
            _currentTicks += (long)(delta.TotalSeconds * Stopwatch.Frequency);
        }
    }
}
