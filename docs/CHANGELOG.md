# SimpleDisk — Changelog

## Phase 3 — Storage Analysis and Large File Detection
- Added `FileCategory`, `FileAgeBucket`, table-driven `FileCategoryMap` (with $O(1)$ `ExtensionId` array pre-mapping), `StorageAnalysisResult`, and `CleanupBasketItem` to `SimpleDisk.Core`.
- Added `IStorageAnalyzer` / `StorageAnalyzer` and `ICleanupBasket` / `InMemoryCleanupBasket` in `SimpleDisk.Application`.
- Integrated `LiveChartsCore.SkiaSharpView.WPF` (`2.0.5`) in `SimpleDisk.Presentation` with custom token-matched `ChartPalette`.
- Built `StorageAnalyzerPage` with LiveCharts2 Donut Chart (space by category), Bar Chart (top folders), virtualized lazy-expanding Folder Explorer tree with breadcrumb bar and Explorer/Clipboard actions, File Age Buckets card (with NTFS/exFAT last-accessed reliability note), and Top Extensions card.
- Built `LargeFilesPage` with virtualized `DataGrid`, quick size threshold filters (`>100 MB`, `>500 MB`, `>1 GB`, custom MB), category filter, search, sorting, file properties inspector, and Cleanup Basket selection checkboxes.
- Updated `DashboardViewModel` to show top category usage, largest folder, and largest file insights after scanning.

## Phase 2 — Drive Detection and Scanning
- Added `DriveDescriptor`, `DriveKind`, `ScanSessionStatus`, `ScanSession`, `ScanErrorEntry`, and `ScanRecord` to `SimpleDisk.Core`.
- Implemented compact in-memory index (`FolderNode`, `FileRecord` value-type struct, and `ExtensionTable` 16-bit extension interning) with iterative post-order bottom-up folder size aggregation (`RecalculateAggregatesBottomUp()`).
- Added `IDriveService`, `IScanService`, `IScanHistoryStore`, `ScanProgressDto`, and `ThrottledProgress<T>` (~10 Hz UI update throttling) in `SimpleDisk.Application`.
- Implemented `Win32VolumeInterop` (`LibraryImport` for `GetVolumeInformationW`), `DriveCapabilityMapper`, and `WindowsDriveService` (with 2.5s arrival/removal monitoring) in `SimpleDisk.Infrastructure`.
- Implemented `FileSystemScanner` using `System.IO.Enumeration.FileSystemEnumerator<T>` with adaptive subtree parallelism, reparse-point skipping, cloud placeholder safety, per-folder error resilience, and mid-scan drive disconnection handling.
- Added `SqliteScanHistoryStore` and EF Core migration `20261105000000_AddScanRecords` persisting scan summary rows to `%LocalAppData%\SimpleDisk\simpledisk.db`.
- Updated `DashboardPage` and `ScanHistoryPage` to show live drive cards, capability badges, inline throttled scan progress with cancel support, and persisted scan history.
- Added developer sandbox generator script `tools/CreateTestSandbox.ps1`.

## Phase 1 — Foundation and UI
- Created four-layer solution (`SimpleDisk.Core`, `SimpleDisk.Application`, `SimpleDisk.Infrastructure`, `SimpleDisk.Presentation`) and unit test projects (`SimpleDisk.Core.Tests`, `SimpleDisk.Application.Tests`).
- Configured `Microsoft.Extensions.Hosting`, Serilog rolling daily file logging (`%LocalAppData%\SimpleDisk\logs`), and global unhandled exception handlers.
- Implemented `IProtectedPathPolicy` / `ProtectedPathPolicy` in `SimpleDisk.Core`.
- Built WPF-UI dark shell window with centralized charcoal + blue design tokens, sidebar navigation, 8 placeholder views, and SQLite settings persistence (`%LocalAppData%\SimpleDisk\simpledisk.db`).
