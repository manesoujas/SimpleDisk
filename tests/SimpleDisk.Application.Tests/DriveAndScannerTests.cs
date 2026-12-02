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
    public void DriveCapabilityMapper_ShouldClassifyNtfsUsbDriveAsExternal_AndPreferVolumeGuid()
    {
        const string expectedGuid = "GUID:12345678-9ABC-DEF0-1234-56789ABCDEF0";

        // 1. NTFS external USB SSD reporting DriveType.Fixed with BusTypeUsb
        var usbNtfsMeta = new Win32VolumeInterop.VolumeMetadata(
            SerialNumberHex: "ABCD-1234",
            VolumeName: "Samsung T7",
            FileSystemName: "NTFS",
            FileSystemFlags: Win32VolumeInterop.FileSupportsHardLinks,
            LastWin32Error: 0,
            Succeeded: true,
            VolumeGuidId: expectedGuid,
            BusKind: StorageBusKind.Usb,
            IsRemovableMedia: false);

        var usbNtfsDrive = DriveCapabilityMapper.Map(new DriveCapabilityMapper.RawDriveSnapshot(
            RootPath: @"E:\",
            DriveType: DriveType.Fixed,
            IsReady: true,
            FallbackLabel: "Samsung T7",
            FallbackFileSystem: "NTFS",
            TotalBytes: 1_000_000_000_000L,
            FreeBytes: 400_000_000_000L,
            HasRecycleBinFolderOnDisk: true,
            VolumeMetadata: usbNtfsMeta));

        usbNtfsDrive.Kind.Should().Be(DriveKind.External);
        usbNtfsDrive.BusKind.Should().Be(StorageBusKind.Usb);
        usbNtfsDrive.VolumeId.Should().Be(expectedGuid);
        usbNtfsDrive.LegacySerialVolumeId.Should().Be("ABCD-1234");
        usbNtfsDrive.SupportsHardLinks.Should().BeTrue();

        // 2. Internal NVMe fixed volume
        var nvmeMeta = new Win32VolumeInterop.VolumeMetadata(
            SerialNumberHex: "1122-3344",
            VolumeName: "Data",
            FileSystemName: "NTFS",
            FileSystemFlags: Win32VolumeInterop.FileSupportsHardLinks,
            LastWin32Error: 0,
            Succeeded: true,
            VolumeGuidId: null,
            BusKind: StorageBusKind.Nvme,
            IsRemovableMedia: false);

        var nvmeDrive = DriveCapabilityMapper.Map(new DriveCapabilityMapper.RawDriveSnapshot(
            RootPath: @"D:\",
            DriveType: DriveType.Fixed,
            IsReady: true,
            FallbackLabel: "Data",
            FallbackFileSystem: "NTFS",
            TotalBytes: 2_000_000_000_000L,
            FreeBytes: 1_200_000_000_000L,
            HasRecycleBinFolderOnDisk: true,
            VolumeMetadata: nvmeMeta));

        nvmeDrive.Kind.Should().Be(DriveKind.Internal);
        nvmeDrive.BusKind.Should().Be(StorageBusKind.Nvme);
        nvmeDrive.VolumeId.Should().Be("1122-3344");
        nvmeDrive.LegacySerialVolumeId.Should().Be("1122-3344");

        // 3. System drive always remains Internal for safety even if bus reports USB
        var systemDriveRoot = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:") + "\\";
        var systemDrive = DriveCapabilityMapper.Map(new DriveCapabilityMapper.RawDriveSnapshot(
            RootPath: systemDriveRoot,
            DriveType: DriveType.Fixed,
            IsReady: true,
            FallbackLabel: "Windows",
            FallbackFileSystem: "NTFS",
            TotalBytes: 500_000_000_000L,
            FreeBytes: 100_000_000_000L,
            HasRecycleBinFolderOnDisk: true,
            VolumeMetadata: usbNtfsMeta));

        systemDrive.Kind.Should().Be(DriveKind.Internal);
    }

    [Fact]
    public void Win32VolumeInterop_ShouldFormatVolumeGuid_AndMapWin32BusTypes()
    {
        Win32VolumeInterop.FormatVolumeGuidId(@"\\?\Volume{12345678-9abc-def0-1234-56789abcdef0}\")
            .Should().Be("GUID:12345678-9ABC-DEF0-1234-56789ABCDEF0");

        Win32VolumeInterop.FormatVolumeGuidId(null).Should().BeNull();
        Win32VolumeInterop.FormatVolumeGuidId(@"\\?\Volume{not-a-guid}\").Should().BeNull();

        Win32VolumeInterop.MapWin32BusType(7).Should().Be(StorageBusKind.Usb);
        Win32VolumeInterop.MapWin32BusType(11).Should().Be(StorageBusKind.Sata);
        Win32VolumeInterop.MapWin32BusType(12).Should().Be(StorageBusKind.Sd);
        Win32VolumeInterop.MapWin32BusType(17).Should().Be(StorageBusKind.Nvme);
        Win32VolumeInterop.MapWin32BusType(8).Should().Be(StorageBusKind.Raid);
        Win32VolumeInterop.MapWin32BusType(14).Should().Be(StorageBusKind.Virtual);
        Win32VolumeInterop.MapWin32BusType(999).Should().Be(StorageBusKind.Unknown);
    }

    [Fact]
    public void FileSystemScanner_ShouldChooseBusAwareParallelism()
    {
        var usbExternal = CreateSandboxDriveDescriptor(@"E:\") with
        {
            Kind = DriveKind.External,
            BusKind = StorageBusKind.Usb
        };
        var nvmeInternal = CreateSandboxDriveDescriptor(@"C:\") with
        {
            Kind = DriveKind.Internal,
            BusKind = StorageBusKind.Nvme
        };
        var sataInternal = CreateSandboxDriveDescriptor(@"D:\") with
        {
            Kind = DriveKind.Internal,
            BusKind = StorageBusKind.Sata
        };

        FileSystemScanner.DetermineMaxParallelism(usbExternal).Should().Be(2);
        FileSystemScanner.DetermineMaxParallelism(nvmeInternal).Should().BeInRange(4, 8);
        FileSystemScanner.DetermineMaxParallelism(sataInternal).Should().BeInRange(2, 4);
    }

    [Fact]
    public async Task WindowsDriveService_NotifyTopologyChanged_ShouldDebounceRapidEvents()
    {
        using var service = new WindowsDriveService(NullLogger<WindowsDriveService>.Instance);
        var eventCount = 0;
        var fired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        service.DrivesChanged += (_, _) =>
        {
            Interlocked.Increment(ref eventCount);
            fired.TrySetResult();
        };

        for (var i = 0; i < 5; i++)
        {
            service.NotifyTopologyChanged('E');
            await Task.Delay(25);
        }

        await fired.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await Task.Delay(200);

        Volatile.Read(ref eventCount).Should().Be(1);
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
