# SimpleDisk

**SimpleDisk** is a safety-first Windows desktop storage analyzer, exact duplicate finder, and reversible cleanup utility built on **.NET 10 LTS** and **WPF (`WPF-UI`)**.

## Key Features (Phases 1 to 8 Complete)

- **Dashboard:** Live internal & USB drive detection (`DriveInfo` + Win32 `GetVolumeInformationW`), read-only `FileSystemEnumerator` scanning, **Storage Health Score (0–100)**, and explainable **Storage Insights**.
- **Storage Analyzer:** Interactive `LiveCharts2` category & top-folder charts, lazy-loaded virtualized folder tree with breadcrumb navigation, file age buckets (`< 1 month` to `> 2 years`), and extension breakdown.
- **Duplicate Finder:** 6-stage exact duplicate detection pipeline:
  1. Candidate filter (skips 0-byte files, protected paths, reparse points, and cloud placeholders)
  2. Exact file size grouping
  3. NTFS hard-link collapse via Win32 `GetFileInformationByHandle`
  4. Partial 64 KB head + 64 KB tail SHA-256 hashing (`ArrayPool<byte>.Shared`)
  5. Full streamed SHA-256 checksums backed by bulk SQLite `FileHashCache`
  6. Optional byte-for-byte verification + deterministic `KeeperSuggestionPolicy` with plain-English keeper reasons and UI/engine keeper safeguards.
- **Large Files:** Fast min-heap extraction of the largest files with threshold presets, category filtering, search, and **Add to Cleanup Basket**.
- **Junk Files:** 13 allowlist-based recommendation rules (`UserTempFilesRule`, `BrowserCacheRule`, `ThumbnailIconCacheRule`, `UserCrashDumpsRule`, `PartialDownloadsRule`, `OldInstallersInDownloadsRule`, `OldUserLogsRule`, `BackupLeftoversRule`, `EmptyFoldersRule`, `RemovableDriveJunkRule`, etc.) with `Safe`, `Review`, and `Caution` badges and plain-English *"Why is this recommended?"* and *"What happens if removed?"* explanations.
- **Cleanup Assistant:** Single destructive choke-point (`SafeCleanupExecutor`), **Dry-Run Preview** enabled by default, Windows Recycle Bin on fixed drives, and same-volume `.SimpleDisk_Quarantine` with one-click **Restore** on removable drives.
- **Scan History & Trends:** Historical used-space trend chart, two-snapshot folder & category growth comparison, and offline HTML/CSV report export with `%USERPROFILE%` path anonymization.
- **Settings & Diagnostics:** SQLite-backed preferences, custom exclusion paths, SHA-256 hash cache purge, one-click local data wipe, and anonymized diagnostic summary copy.

## Build & Run

```powershell
dotnet build SimpleDisk.sln --no-restore -m:1
dotnet test SimpleDisk.sln --no-build -m:1
dotnet run --project src/SimpleDisk.Presentation/SimpleDisk.Presentation.csproj
```

## Generate Safe Test Sandbox

```powershell
powershell -ExecutionPolicy Bypass -File .\tools\CreateTestSandbox.ps1
```
