# SimpleDisk — Architectural Decisions (`DECISIONS.md`)

## Phase 1 — Foundation and UI
1. **Centralized Design Tokens (`Themes/DesignTokens.xaml`):**
   - All colors, corner radii, spacing values, and typography sizes are declared in `DesignTokens.xaml` and consumed via `StaticResource` in `ComponentStyles.xaml` and Views. No hex color literals exist in View files.
2. **ViewModel-First Navigation (`INavigationService`):**
   - `INavigationService` lives in `SimpleDisk.Application` and uses the `AppPage` enum so ViewModels navigate without referencing WPF Views. `MainWindow.xaml` maps each `PageViewModelBase` subtype to its corresponding WPF `UserControl` via `DataTemplate`s.
3. **Transitive SQLitePCLRaw Advisory Suppression:**
   - `Microsoft.EntityFrameworkCore.Sqlite` 10.0.5 depends transitively on `SQLitePCLRaw.lib.e_sqlite3` 2.1.11 (`GHSA-2m69-gcr7-jv3q`). Because `TreatWarningsAsErrors` is enabled and SimpleDisk only executes parameterized EF Core queries against a local single-user database, `<NuGetAuditSuppress Include="https://github.com/advisories/GHSA-2m69-gcr7-jv3q" />` is configured in `Directory.Build.props`.

## Phase 2 — Drive Detection and Scanning
1. **Compact In-Memory File Index (`FileRecord` & `ExtensionTable`):**
   - Scanned files are stored as `readonly record struct FileRecord` (name, 64-bit size, 64-bit UTC modified/accessed ticks, `FileAttributes`, and `ushort ExtensionId` interned via `ExtensionTable`). Storing ticks (`long`) instead of `DateTimeOffset` and interning extensions into a `ushort` keeps 1 million files well below the 600 MB RAM target.
2. **Iterative Bottom-Up Folder Size Aggregation:**
   - `FolderNode.RecalculateAggregatesBottomUp()` uses an explicit stack post-order traversal rather than recursion so deeply nested paths (>1,000 levels) never risk a `StackOverflowException`.
3. **Win32 Volume Probing via `LibraryImport`:**
   - `Win32VolumeInterop` uses source-generated `[LibraryImport("kernel32.dll")]` for `GetVolumeInformationW` to read the volume serial number (`XXXX-XXXX`) and volume flags (`FILE_SUPPORTS_HARD_LINKS`, `FILE_READ_ONLY_VOLUME`) without unsafe legacy P/Invoke marshaling overhead.
4. **Adaptive Scanner Parallelism:**
   - `FileSystemScanner` partitions top-level directories across a bounded worker pool: max concurrency is capped at `2` for removable/external/network volumes to prevent head thrashing or USB controller saturation, and scaled up to `Math.Clamp(Environment.ProcessorCount / 2, 2, 6)` for internal SSDs.

## Phase 3 — Storage Analysis and Large File Detection
1. **$O(1)$ ExtensionId-to-Category Lookup (`FileCategoryMap.BuildExtensionIdLookup`):**
   - Instead of performing string parsing or dictionary lookups for each of 1,000,000+ files during analysis, `FileCategoryMap` builds a flat `FileCategory[]` indexed by `ushort ExtensionId`. Analyzing 1M files requires only array indexing per file and completes in tens of milliseconds off the UI thread.
2. **Bounded Min-Heaps (`PriorityQueue`) for Top Folders and Large Files:**
   - `StorageAnalyzer` uses `PriorityQueue<TElement, long>` bounded to the requested top-K count so memory allocation stays $O(K)$ rather than sorting all 1M files.
3. **Lazy Virtualized Folder Tree (`FolderTreeItemViewModel`):**
   - Each folder node inserts a lightweight sentinel child (`IsPlaceholder`) if `Subfolders.Count > 0` and only instantiates child `FolderTreeItemViewModel` instances when expanded by the user, combined with `VirtualizingStackPanel.VirtualizationMode="Recycling"`.

