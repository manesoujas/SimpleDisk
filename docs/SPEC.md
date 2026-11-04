# SimpleDisk — Master Specification

## 1. Product
**SimpleDisk** is a Windows desktop utility that helps non-technical users understand and safely reclaim storage across internal drives, USB pendrives, and external hard drives.

**Core promise:** *"We tell you why a file is safe to remove, and we never delete anything without asking."*

## 2. Locked Technical Decisions
- **Runtime / Language:** .NET 10 LTS, C# 14 (`Nullable` enabled, `TreatWarningsAsErrors` enabled)
- **UI Framework:** WPF + `WPF-UI` (Fluent dark theme, custom charcoal + blue design tokens)
- **Pattern:** MVVM (`CommunityToolkit.Mvvm`)
- **Hosting / DI:** `Microsoft.Extensions.Hosting`
- **Persistence:** SQLite + EF Core (`%LocalAppData%\SimpleDisk\simpledisk.db`) strictly for settings, scan summaries, scan history, and quarantine metadata
- **File Index:** Compact in-memory folder/file tree (`FolderNode`, `FileRecord`, `ExtensionTable`)
- **Logging:** Serilog rolling daily file sink (`%LocalAppData%\SimpleDisk\logs`)
- **Charts:** LiveCharts2 (from Phase 3)
- **Tests:** xUnit + FluentAssertions + NSubstitute

## 3. Architecture & Dependency Rules
- `SimpleDisk.Presentation` -> `SimpleDisk.Application`, `SimpleDisk.Core` (and `SimpleDisk.Infrastructure` in composition root only)
- `SimpleDisk.Infrastructure` -> `SimpleDisk.Application`, `SimpleDisk.Core`
- `SimpleDisk.Application` -> `SimpleDisk.Core`
- `SimpleDisk.Core` -> Zero external dependencies

## 4. Non-Negotiable Safety Rules
1. Never delete automatically; every destructive action requires explicit user confirmation.
2. Protected paths (`IProtectedPathPolicy`) are never offered for cleanup.
3. Explain every recommendation with a plain-English reason and risk level (`Safe`, `Review`, `Caution`).
4. Prefer reversible actions: Windows Recycle Bin on fixed drives; same-volume `.SimpleDisk_Quarantine` folder on removable drives.
5. Dry-run preview mode for every cleanup action.
6. Local only: no telemetry, no network calls, no file content logging.
7. Read-only scanning: the scanner never writes to scanned drives.

## 5. Removable & External Drive Rules
- Identify drives by volume serial number + label (`VolumeId`), not drive letter alone.
- Detect capabilities (`IsWritable`, `IsReadOnly`, `IsLocked`, `HasRecycleBin`, `SupportsHardLinks`, `FileSystem`) rather than relying on `DriveType` alone.
- Handle mid-scan disconnection gracefully (`DriveDisconnected` state with partial results preserved).
- Skip reparse points/symlinks and never trigger cloud placeholder downloads (`RECALL_ON_DATA_ACCESS` / `OFFLINE`).

