# SimpleDisk

**SimpleDisk** is a Windows desktop utility built with .NET 10 and WPF-UI that helps users understand and safely reclaim disk storage across internal drives, USB pendrives, and external hard drives.

> **Core Promise:** *"We tell you why a file is safe to remove, and we never delete anything without asking."*

---

## Architecture Summary

SimpleDisk follows a **four-layer modular monolith** architecture where dependencies strictly point inward:

```text
SimpleDisk.sln
├── src/
│   ├── SimpleDisk.Presentation    WPF app, Views, ViewModels, Themes, navigation
│   ├── SimpleDisk.Application     Use cases, DTOs, interfaces (ports), navigation & throttling services
│   ├── SimpleDisk.Core            Entities, value objects, compact file index, domain policies (ZERO external dependencies)
│   └── SimpleDisk.Infrastructure  EF Core (SQLite), Win32 drive detection, FileSystemEnumerator scanner, Serilog logging
└── tests/
    ├── SimpleDisk.Core.Tests
    └── SimpleDisk.Application.Tests
```

### Dependency Rules
- `SimpleDisk.Presentation` → `SimpleDisk.Application`, `SimpleDisk.Core` (and `SimpleDisk.Infrastructure` **only** in the composition root `App.xaml.cs` for DI registration)
- `SimpleDisk.Infrastructure` → `SimpleDisk.Application`, `SimpleDisk.Core`
- `SimpleDisk.Application` → `SimpleDisk.Core`
- `SimpleDisk.Core` → **Nothing** (zero project or external package references)

### Key Technical Features (Phases 1–3)
- **Runtime & Language:** .NET 10 LTS (`net10.0` / `net10.0-windows`), C# 14, nullable reference types enabled, warnings treated as errors.
- **UI & Styling:** WPF + `WPF-UI` (Fluent Window & icons) with a custom charcoal + blue dark theme defined via centralized resource tokens (`Themes/DesignTokens.xaml` and `Themes/ComponentStyles.xaml`).
- **Drive Capability Detection:** Uses `DriveInfo` + Win32 `GetVolumeInformationW` (`LibraryImport`) to detect volume serial numbers (`VolumeId`), filesystems (`NTFS`, `exFAT`, `FAT32`, `ReFS`), Recycle Bin availability, hard-link support, and read-only / BitLocker-locked states ("Analyze only" mode), with automatic USB hot-plug detection.
- **High-Throughput Read-Only Scanner:** Built on `System.IO.Enumeration.FileSystemEnumerator<T>` with adaptive bounded parallelism, automatic reparse-point/symlink skipping, cloud placeholder (`RECALL_ON_DATA_ACCESS` / `OFFLINE`) safety, per-folder error capture, mid-scan USB disconnect recovery (`DriveDisconnected`), and ~10 Hz throttled UI progress updates.
- **Storage Analyzer & Large Files:** Off-UI-thread `StorageAnalyzer` with $O(1)$ `ExtensionId` category mapping, LiveCharts2 Donut & Bar charts, virtualized lazy-expanding Folder Explorer tree with breadcrumb navigation, file age buckets, and virtualized Large Files `DataGrid` with in-memory Cleanup Basket selection.
- **Compact In-Memory Index:** Stores scanned files as lightweight `FileRecord` structs with 16-bit interned extensions (`ExtensionTable`) and iterative bottom-up `FolderNode` size aggregation.
- **Local Persistence:** SQLite + EF Core (`%LocalAppData%\SimpleDisk\simpledisk.db`) used strictly for settings and scan summary records (`ScanRecord`).
- **Local Logging:** Serilog rolling daily file sink (`%LocalAppData%\SimpleDisk\logs\simpledisk-YYYYMMDD.log`) with 14-day retention.

---

## Build, Test, and Run Instructions

### 1. Restore Packages
```powershell
dotnet restore SimpleDisk.sln
```

### 2. Build Solution (Zero Warnings)
```powershell
dotnet build SimpleDisk.sln --no-restore
```

### 3. Run Unit Tests
```powershell
dotnet test SimpleDisk.sln --no-build
```

### 4. Generate a Safe Test Sandbox & Run the Application
```powershell
powershell -ExecutionPolicy Bypass -File .\tools\CreateTestSandbox.ps1
dotnet run --project src/SimpleDisk.Presentation/SimpleDisk.Presentation.csproj
```

---

## Local Data Locations

All application data stays strictly local on disk (no telemetry or network calls):
- **SQLite Database:** `%LocalAppData%\SimpleDisk\simpledisk.db`
- **Rolling Logs:** `%LocalAppData%\SimpleDisk\logs\simpledisk-YYYYMMDD.log`
