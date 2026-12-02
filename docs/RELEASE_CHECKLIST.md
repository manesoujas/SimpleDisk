# SimpleDisk — Release Checklist, Release Notes (v1.0.0) & Handover

## 1. Release Checklist Status
- [x] **Architecture:** 4 projects (`Core`, `Application`, `Infrastructure`, `Presentation`) + 2 test projects (`Core.Tests`, `Application.Tests`). `SimpleDisk.Core` has zero external NuGet dependencies.
- [x] **Zero Warnings & Green Tests:** `dotnet build SimpleDisk.sln --no-restore -m:1` -> 0 warnings, 0 errors; `dotnet test` -> 100% passing.
- [x] **Single Cleanup Choke-Point:** `SafeCleanupExecutor` enforces confirmed `CleanupPlan`, `ProtectedPathPolicy`, pre-flight checks, duplicate keeper safeguard, and same-volume quarantine.
- [x] **Design Tokens:** Zero hard-coded hex colors in any View `.xaml`.

## 2. Release Notes — SimpleDisk v1.0.0
- **Dashboard:** Live internal & USB drive detection, read-only `FileSystemEnumerator` scanner, Storage Health Score (0–100), and explainable Storage Insights.
- **Storage Analyzer:** LiveCharts2 category & top-folder charts, lazy-loaded folder tree with breadcrumb navigation, age buckets, and extension table.
- **Duplicate Finder:** 6-stage exact duplicate pipeline (size grouping, NTFS hard-link collapse, 64 KB head/tail hash, full SHA-256 with SQLite cache, optional byte-by-byte verification, deterministic Suggested Keeper policy).
- **Large Files & Junk Files:** Fast filtered large-file browser and 13 allowlist recommendation rules with plain-English *"Why is this recommended?"* and *"What happens if removed?"* explanations.
- **Cleanup Assistant:** Dry-Run Preview on by default, Windows Recycle Bin on fixed drives, same-volume `.SimpleDisk_Quarantine` with one-click Restore on removable drives.
- **Scan History & Trends:** Historical GB trend chart, two-snapshot folder/category delta comparison, and offline HTML/CSV report export with `%USERPROFILE%` anonymization.

