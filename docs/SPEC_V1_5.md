# SimpleDisk — v1.5 / v2.0 Upgrade Specification

**Status:** Draft for Review  
**Baseline:** Extends [SPEC.md](./SPEC.md) (v1.0.0 — Phases 1–8 Complete)  
**Target Releases:** v1.5 (Phases 9–14, 16) and v2.0 (Phase 15)

---

## 1. Purpose, Core Promise & Inherited Invariants

SimpleDisk v1.0 proved out a safety-first Windows storage analyzer, exact duplicate finder, junk recommendation engine, and reversible cleanup pipeline. This specification defines the next major capability, accuracy, UX, and engineering upgrades across **8 tracks** organized into **Phases 9–16**.

### 1.1 Inherited Non-Negotiable Safety Rules (from `docs/SPEC.md`)
Every new feature in this spec **must** preserve all v1.0 safety invariants:
1. **Zero silent mutations:** No file is ever deleted, moved, or renamed without explicit user confirmation.
2. **Protected path enforcement:** `IProtectedPathPolicy` and user `ExcludedPaths` block every destructive or organizing operation.
3. **Plain-English explainability:** Every recommendation, similarity match, or organizer move explains *why* it was matched and *what happens if applied*.
4. **Reversible by default:** Fixed drives use the Windows Recycle Bin; removable drives use same-volume `.SimpleDisk_Quarantine`; folder organization writes a persistent undo journal before moving any file.
5. **Dry-Run Preview first:** Every cleanup or file-move operation defaults to Dry-Run Preview.
6. **100% local & private:** Zero telemetry, zero background network calls, zero file content logging.
7. **Read-only scanning & least privilege:** Standard `asInvoker` execution; never triggers cloud placeholder hydration (`Offline`, `RecallOnOpen`, `RecallOnDataAccess`, `Unpinned`); always skips reparse points/symlinks.

### 1.2 Quality Attributes (Ranked)
1. **Safety & Reversibility** — Never lose user data; fail closed on any ambiguity or mid-operation drive disconnect.
2. **Responsiveness & Memory Budget** — UI thread never blocks; <= 600 MB RAM for 1M files; interactive search/treemap updates in < 100 ms.
3. **Clarity for Non-Technical Users** — Visual-first storage understanding, plain-English badges, progressive disclosure for developer/power-user tools.
4. **Windows Hardware Accuracy** — Real Win32 bus & volume identity over heuristics.
5. **Clean Architecture & Testability** — `SimpleDisk.Core` keeps **zero external NuGet dependencies**; `SafeCleanupExecutor` remains the single deletion choke-point.

---

## 2. Architecture & Layer Placement

All 8 tracks slot into the existing 4-project Clean Architecture (`Presentation` -> `Application` -> `Core` <- `Infrastructure`) without introducing new top-level projects except `tests/SimpleDisk.Infrastructure.Tests`:

```mermaid
flowchart TB
    subgraph Presentation["SimpleDisk.Presentation (WPF + WPF-UI)"]
        UI1["StorageAnalyzerPage\n(Treemap + Global Search)"]
        UI2["DuplicateFinderPage\n(Exact + Similar Photos Tabs)"]
        UI3["FolderOrganizerPage & FolderComparePage"]
        UI4["ThemeManager (Dark/Light/System)\n+ SingleInstanceActivator\n+ WM_DEVICECHANGE Listener"]
    end

    subgraph Application["SimpleDisk.Application (Services & Rules)"]
        APP1["FileSearchService & TreemapBuilder"]
        APP2["DeveloperJunkRules (Opt-In)"]
        APP3["SimilarPhotoService"]
        APP4["SmartFolderOrganizer\n(Dry-Run + Undo Journal)"]
        APP5["FolderComparisonService\n+ ScheduledScanCoordinator"]
    end

    subgraph Core["SimpleDisk.Core (Zero NuGet Dependencies)"]
        CORE1["SquarifiedTreemapLayout\n+ SearchQueryParser"]
        CORE2["PerceptualHash (dHash/pHash)\n+ BK-Tree Hamming Clusterer"]
        CORE3["OrganizerRuleEngine & FolderDiffModels"]
        CORE4["ProtectedPathPolicy + Entities"]
    end

    subgraph Infrastructure["SimpleDisk.Infrastructure (Win32 + SQLite + Skia)"]
        INF1["Win32VolumeInterop\n(IOCTL BusType + Volume GUID)"]
        INF2["SkiaImageHashDecoder\n+ SqlitePerceptualHashStore"]
        INF3["SqliteOrganizerJournalStore\n+ WindowsTaskSchedulerAdapter"]
        INF4["RealFileSystem + SimpleDiskDbContext"]
    end

    Presentation --> Application
    Presentation --> Core
    Application --> Core
    Infrastructure --> Application
    Infrastructure --> Core
```

---

## 3. Phased Delivery Roadmap

| Phase | Target | Track | Summary | Key Dependencies |
|---|---|---|---|---|
| **Phase 9** | v1.5 | Windows Drive Interop & Hotplug | `IOCTL_STORAGE_QUERY_PROPERTY` (`BusType`), `\\?\Volume{GUID}\` identity, `WM_DEVICECHANGE` live drive refresh | None (foundational) |
| **Phase 10** | v1.5 | Treemap + Instant Global Search | Interactive squarified treemap control + sub-100ms in-memory search & filter across `FolderNode` | Existing `FolderNode` index |
| **Phase 11** | v1.5 | Theme System & Single-Instance Focus | `Dark`/`Light`/`System` themes via `DynamicResource`, `ChartPalette` sync, named-pipe window activation | `DesignTokens.xaml` |
| **Phase 12** | v1.5 | Developer & Power-User Cleanup Rules | Opt-in rules for stale `node_modules`, `bin`/`obj`, NuGet/npm/pip/Cargo caches, Gradle/Maven caches | `IRecommendationRule`, `AppSettings` |
| **Phase 13** | v1.5 | Perceptual Similar Photo Finder | 64-bit `dHash` (optional `pHash`), SkiaSharp decode (already referenced via LiveCharts2), Hamming clustering, SQLite cache | `IProtectedPathPolicy`, `ICleanupBasket` |
| **Phase 14** | v1.5 | Smart Folder Organizer | Rule-based sorting for `Downloads`/`Desktop`, Dry-Run preview, SQLite Undo Journal, zero deletions | `IFileSystem`, `IProtectedPathPolicy` |
| **Phase 15** | v2.0 | Folder Comparison & Scheduled Scans | Side-by-side two-folder diff + Windows Task Scheduler weekly health scans & toast notifications | `FileSystemScanner`, `StorageInsightEngine` |
| **Phase 16** | v1.5/v2.0 | Engineering, Tests & Packaging | `SimpleDisk.Infrastructure.Tests`, ViewModel cleanup, self-contained single-file + Inno Setup / MSIX packaging | Continuous alongside Phases 9–15 |

---

## 4. Detailed Feature Specifications

---

### Track 1 (Phase 9): True USB/External Drive Detection & Live Hotplug Refresh

#### 4.1 Problem Statement
In [DriveCapabilityMapper.cs](../src/SimpleDisk.Infrastructure/Drives/DriveCapabilityMapper.cs), `IsLikelyExternalFixedDrive` currently relies on a filesystem heuristic (`exFAT`/`FAT32` or missing `$Recycle.Bin`). External USB SSDs and HDDs formatted as **NTFS** report `DriveType.Fixed` and are misclassified as `DriveKind.Internal`, causing incorrect concurrency limits and cleanup strategy defaults. Additionally, `VolumeId` uses 32-bit `SerialNumberHex`, which can collide or fall back to a drive letter, and newly plugged USB drives require a manual refresh click.

#### 4.2 Win32 Interop Design (`SimpleDisk.Infrastructure.Drives`)
Extend [Win32VolumeInterop.cs](../src/SimpleDisk.Infrastructure/Drives/Win32VolumeInterop.cs) using `[LibraryImport]` (source-generated P/Invoke, zero runtime marshaling overhead):
1. **Storage Bus Query (`IOCTL_STORAGE_QUERY_PROPERTY = 0x002D1400`):**
   - Open volume handle via `CreateFileW(@"\\.\X:", dwDesiredAccess: 0, FILE_SHARE_READ | FILE_SHARE_WRITE, OPEN_EXISTING)` — **note:** `dwDesiredAccess = 0` queries device metadata without requiring administrator elevation (`asInvoker`).
   - Send `STORAGE_PROPERTY_QUERY { PropertyId = StorageDeviceProperty (0), QueryType = PropertyStandardQuery (0) }` and read `STORAGE_DEVICE_DESCRIPTOR.BusType` (`STORAGE_BUS_TYPE`).
   - Classify `BusTypeUsb (7)`, `BusType1394 (4)`, `BusTypeSd (12)`, `BusTypeMmc (13)` on a `DriveType.Fixed` volume as `DriveKind.External`.
   - Classify `BusTypeNvme (17)`, `BusTypeSata (11)`, `BusTypeRaid (8)`, `BusTypeSas (10)`, `BusTypeScsi (1)` on `DriveType.Fixed` as `DriveKind.Internal`.
   - Retain the v1.0 filesystem heuristic **only as a fallback** if `DeviceIoControl` fails (e.g., restricted virtualized environment).
2. **Stable Volume GUID (`GetVolumeNameForVolumeMountPointW`):**
   - Query `\\?\Volume{xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx}\` and normalize to `GUID:{xxxxxxxx-...}` for `DriveDescriptor.VolumeId`.
   - Store `LegacySerialVolumeId` (optional mapping helper) so existing v1.0 `ScanRecords` and `ScanSnapshots` keyed by `SerialNumberHex` remain readable and matchable in History/Trends.
   - Fall back to `SerialNumberHex` -> `VOL-{Letter}` only if `GetVolumeNameForVolumeMountPointW` fails.
3. **Live Hotplug Monitoring (`IDriveChangeNotifier`):**
   - New interface `IDriveChangeNotifier` in `SimpleDisk.Application.Abstractions` exposing `event EventHandler<DriveTopologyChangedEventArgs>? DrivesChanged`.
   - Presentation hooks `HwndSource.AddHook` on `MainWindow` for `WM_DEVICECHANGE (0x0219)` with `DBT_DEVICEARRIVAL (0x8000)` and `DBT_DEVICEREMOVECOMPLETE (0x8004)` (`DEV_BROADCAST_HDR.dbch_devicetype == DBT_DEVTYP_VOLUME (2)`).
   - Debounce rapid mount events by `350 ms` before triggering `DashboardViewModel.RefreshDrivesCommand`.
   - Never interrupt an active scan on an unaffected drive; if the removed volume bitmask matches the currently scanned drive, let `FileSystemScanner`'s existing `DriveDisconnected` recovery handle it cleanly.

#### 4.3 Domain Model Updates (`SimpleDisk.Core`)
- Add `public StorageBusKind BusKind { get; init; } = StorageBusKind.Unknown;` (`Unknown`, `Nvme`, `Sata`, `Usb`, `Sd`, `Network`, `Optical`, `Virtual`) to `DriveDescriptor`.
- Use `BusKind` in `FileSystemScanner.DetermineMaxParallelism`: `Nvme` -> `Math.Clamp(ProcessorCount, 4, 8)`, `Sata` -> `4`, `Usb`/`Sd` -> `2` (prevents USB controller saturation).

#### 4.4 Acceptance Criteria
- An NTFS-formatted USB SSD reporting `DriveType.Fixed` with `BusTypeUsb` maps to `DriveKind.External` and `BusKind = StorageBusKind.Usb`.
- Plugging or ejecting a USB pendrive updates the Dashboard drive list automatically within 1 second without clicking Refresh.
- `DriveCapabilityMapper` unit tests cover `BusTypeUsb`, `BusTypeNvme`, `BusTypeSata`, `DeviceIoControl` failure fallback, and Volume GUID fallback.
- Works under standard user privilege (`asInvoker`) with zero UAC prompts.

---

### Track 2 (Phase 10): Interactive Treemap & Instant Global File Search

#### 4.5 Interactive Squarified Treemap (`StorageAnalyzerPage`)
- **Core Layout Engine (`SimpleDisk.Core.Analysis.SquarifiedTreemapLayout`):**
  - Pure, deterministic squarified treemap algorithm (Bruls–Huizing–van Wijk) with **zero WPF dependencies** so it is 100% unit-testable in `SimpleDisk.Core.Tests`.
  - Inputs: `FolderNode root`, `double viewportWidth`, `double viewportHeight`, `TreemapOptions (MaxDepth = 2, MaxTiles = 250, MinTileAreaPx = 160)`.
  - Outputs: `IReadOnlyList<TreemapTile>` (`FullPath`, `DisplayName`, `SizeBytes`, `IsFolder`, `FileCategory`, `X`, `Y`, `Width`, `Height`, `Depth`).
  - Aggregates small tail items into a single `"Other (N items)"` tile so rendering stays crisp and O(N) bounded even in folders with 50,000 files.
- **WPF Rendering Control (`SimpleDisk.Presentation.Controls.TreemapCanvas`):**
  - Custom lightweight `FrameworkElement` using `DrawingContext` (`OnRender` override) instead of thousands of XAML `Border` controls — renders 250 tiles in < 5 ms with minimal GC pressure.
  - Colors mapped by `FileCategory` via theme-aware `ChartPalette` brushes (zero hardcoded hex in XAML).
  - **Interactions:**
    - Hover: Highlight border + rich tooltip (`Name`, `FullPath`, `Size`, `% of current folder`, `Category`, `File count`).
    - Single-click: Selects node and syncs with the `FolderTree` & breadcrumb bar.
    - Double-click folder tile: Drills into that folder (updates breadcrumbs; `Backspace` or breadcrumb click zooms back up).
    - Right-click context menu: *Open in File Explorer*, *Copy Path*, *Add to Cleanup Basket* (blocked if `ProtectedPathPolicy.IsProtected(path)`), *Exclude Folder in Settings*.
  - Toggle on `StorageAnalyzerPage` between **Charts View** (existing LiveCharts2 donut + bar) and **Treemap View**, or side-by-side layout on wide windows (>= 1360 px).

#### 4.6 Instant Global File Search
- **Core Query Parser (`SimpleDisk.Core.Analysis.FileSearchQuery`):**
  - Supports plain substring, wildcard (`*.iso`, `backup_*`), extension filter (`ext:mp4,mkv`), size filter (`>500MB`, `<10KB`, `100MB..2GB`), category filter (`cat:Video`), and age filter (`older:180d`).
- **Application Service (`IFileSearchService` / `InMemoryFileSearchService`):**
  - Iterative traversal of `ScanSession.RootFolder` with cancellation token and `MaxResults = 500` cap (sorted by `SizeBytes` descending by default, with sort toggle by Name / Modified Date).
  - Runs off the UI thread (`Task.Run`) with `150 ms` input debounce in UI.
- **UI Placement:**
  - Persistent search bar at the top of `StorageAnalyzerPage` (and keyboard shortcut `Ctrl+K` or `Ctrl+F` from anywhere in the app when a scan is active).
  - Result rows support multi-select -> *Add to Cleanup Basket*, *Open Containing Folder*, and *Reveal in Folder Tree*.

#### 4.7 Performance & Acceptance Criteria
- Treemap layout computes <= 250 tiles for a 500k-file `FolderNode` subtree in < 30 ms; WPF `OnRender` completes in < 10 ms.
- Global search across 1,000,000 indexed `FileRecord`s returns top 500 matches in < 150 ms with zero disk I/O.
- Protected files in treemap or search results clearly display a lock badge and disable *Add to Cleanup Basket*.

---

### Track 3 (Phase 11): Dark / Light / System Theme System & Single-Instance Window Focus

#### 4.8 Theme Architecture (`Dark` / `Light` / `System`)
- **Domain Model (`SimpleDisk.Core.Entities.AppSettings`):**
  - Replace `AppSettings.LockedThemeName` lock in `Normalize()` with `AppThemeMode` values: `"Dark"` (default), `"Light"`, `"System"`. Invalid strings normalize to `"Dark"`.
- **Token Split (`SimpleDisk.Presentation.Themes`):**
  - Split [DesignTokens.xaml](../src/SimpleDisk.Presentation/Themes/DesignTokens.xaml) into:
    - `DesignTokens.Shared.xaml` (corner radii, spacing scale, typography, margins — theme-independent)
    - `DesignTokens.Dark.xaml` (existing charcoal `#15171C` + blue `#3B82F6` palette)
    - `DesignTokens.Light.xaml` (clean crisp light palette: `#F6F7F9` app bg, `#FFFFFF` cards, `#E2E6EE` borders, `#161922` primary text, `#525B6C` secondary text, `#2563EB` primary accent, WCAG AA >= 4.5:1 contrast on all text/status tokens)
  - Convert brush lookups in `ComponentStyles.xaml` and all page XAMLs from `{StaticResource ...}` to `{DynamicResource ...}` for theme color brushes so switching themes updates live without restarting the app.
  - Update `ChartPalette` to resolve live colors from active `Application.Current.Resources` and raise a `ThemeChanged` event so LiveCharts2 series and `TreemapCanvas` repaint immediately.
  - When `"System"` is selected, read `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\AppsUseLightTheme` and subscribe to `SystemEvents.UserPreferenceChanged` (unsubscribed cleanly on `App.OnExit`).
  - Add a Theme selector (`Dark`, `Light`, `Follow Windows`) in `SettingsPage`.

#### 4.9 Single-Instance Window Activation
- Keep the existing `SingleInstanceMutexName` in [App.xaml.cs](../src/SimpleDisk.Presentation/App.xaml.cs).
- Start a local-only, current-user-ACL'd `NamedPipeServerStream` (`SimpleDisk-IPC-{A5B4C3D2-E1F0-9C8D-7E6F-4B3C2D1A0E9F}`, `PipeOptions.CurrentUserOnly`) in the primary instance.
- When a second instance starts and fails to acquire the mutex:
  1. Connect to the named pipe with a `1000 ms` timeout and send `ACTIVATE` (optionally forwarding a folder path CLI argument like `SimpleDisk.exe --scan-folder "D:\Downloads"` in the future).
  2. Primary instance restores `MainWindow` if minimized (`WindowState.Normal`), sets `Topmost = true; Topmost = false; Activate(); Focus();`.
  3. Second instance exits silently with code `0` — only falling back to the informational `MessageBox` if pipe activation times out.

#### 4.10 Acceptance Criteria
- Switching between `Dark`, `Light`, and `System` updates every page, sidebar, card, chart, treemap, and `WelcomeWindow` immediately without restart.
- Zero hardcoded hex colors exist in any View `.xaml` (only inside `DesignTokens.Dark.xaml` and `DesignTokens.Light.xaml`).
- Launching `SimpleDisk.exe` while already running brings the existing window to the foreground within 300 ms and does not spawn a second process.

---

### Track 4 (Phase 12): Developer & Power-User Cleanup Rules

#### 4.11 Motivation & Safety Design
Developers often lose 20–100+ GB to forgotten `node_modules`, `.NET` `bin`/`obj`, and package manager caches. Because deleting active build artifacts or caches can surprise non-technical users, **all developer rules are strictly opt-in** (`AppSettings.EnableDeveloperCleanupRules = false` by default) and clearly grouped under a `"Developer & Build Caches"` category in `JunkFilesPage` and `SettingsPage`.

#### 4.12 New Allowlist Rules (`SimpleDisk.Application.Recommendations.DeveloperRecommendationRules`)
All rules implement `IRecommendationRule` and enforce `ProtectedPathPolicy`, user `ExcludedPaths`, and a configurable staleness window (`AppSettings.DeveloperArtifactStaleDays`, default `30` days):

| RuleId | Name | Target Pattern / Path | Risk Level | Safeguards |
|---|---|---|---|---|
| `dev.stale_node_modules` | Stale `node_modules` Folders | Folders named `node_modules` where sibling `package.json` exists AND newest source file in parent project is older than `StaleDays` | `Review` | Never matches nested `node_modules` separately (rolls up to top `node_modules`); skips if no `package.json` sibling; explains *"Run `npm install` to restore."* |
| `dev.dotnet_bin_obj` | Stale `.NET` `bin` & `obj` Folders | Folders named `bin` or `obj` with a sibling `*.csproj`/`*.fsproj`/`*.vbproj` whose project files haven't changed in `StaleDays` | `Review` | Never matches `bin`/`obj` without a sibling project file; explains *"Rebuilt automatically on next `dotnet build`."* |
| `dev.nuget_http_cache` | NuGet Local HTTP & Plugins Cache | `%LocalAppData%\NuGet\v3-cache` and `%LocalAppData%\NuGet\plugins-cache` | `Safe` | Never touches global packages (`%USERPROFILE%\.nuget\packages`) unless separately enabled; safe HTTP cache only. |
| `dev.npm_pnpm_yarn_cache` | npm / pnpm / Yarn Download Cache | `%LocalAppData%\npm-cache`, `%LocalAppData%\Yarn\Cache`, `%LocalAppData%\pnpm-store` | `Safe` | Verified allowlist paths only; never touches project files. |
| `dev.pip_cargo_gradle_cache` | pip / Cargo / Gradle Download Caches | `%LocalAppData%\pip\cache`, `%USERPROFILE%\.cargo\registry\cache`, `%USERPROFILE%\.gradle\caches\modules-2` | `Safe` | Verified allowlist paths only; skips if locked by running build tool. |
| `dev.rust_target` | Stale Rust `target` Directories | Folders named `target` with sibling `Cargo.toml` inactive > `StaleDays` | `Review` | Explains *"Rebuilt on next `cargo build`."* |

#### 4.13 Acceptance Criteria
- When `AppSettings.EnableDeveloperCleanupRules == false`, zero developer rules emit recommendations.
- When enabled, a folder named `bin` **without** a sibling `*.csproj` is NEVER flagged.
- Nested `node_modules/pkg/node_modules` is never double-counted or emitted as a separate duplicate recommendation.
- All deletions continue to route strictly through `SafeCleanupExecutor` (Recycle Bin / Dry-Run Preview first).

---

### Track 5 (Phase 13): Perceptual Similar Photo Finder (`dHash` / `pHash`)

#### 4.14 Problem Statement
v1.0's `DuplicateDetector` finds **byte-identical** files only (SHA-256). Users frequently accumulate near-identical photos (WhatsApp/Telegram re-compressed copies, resized exports, burst shots, slightly cropped JPEGs) that have different hashes and sizes.

#### 4.15 4-Stage Perceptual Pipeline (`ISimilarPhotoDetector`)
1. **Stage 1 — Safe Image Candidate Filter:**
   - Filters scanned `FileRecord`s by supported extensions (`.jpg`, `.jpeg`, `.png`, `.webp`, `.bmp`, `.gif`), size >= `10 KB` and <= `100 MB`.
   - Applies `ProtectedPathPolicy`, user `ExcludedPaths`, skips reparse points, and **strictly skips cloud placeholder attributes** (`Offline`, `RecallOnOpen`, `RecallOnDataAccess`, `Unpinned`) so OneDrive/iCloud photos are never downloaded.
   - Excludes already-collapsed exact duplicate copies (keeps one representative per exact duplicate group so users aren't shown the same pair twice).
2. **Stage 2 — Perceptual Hash Computation (`SkiaImageHashDecoder` + `PerceptualHashCalculator`):**
   - Uses `SkiaSharp` (already transitively referenced via `LiveChartsCore.SkiaSharpView.WPF`, zero new heavy dependencies!) to decode images downsampled at load time (`SKCodec` scaled decode) into a `9x8` grayscale bitmap -> `64-bit dHash` (horizontal gradient hash).
   - Optional `High Accuracy (pHash DCT)` toggle in UI (`32x32` grayscale -> `8x8` top-left 2D-DCT -> `64-bit pHash`) for better resistance to minor edits.
   - Also captures image `Width`, `Height`, and `Format` during header decode for keeper scoring.
   - Bounded parallelism (`Math.Clamp(ProcessorCount / 2, 2, 4)`), cooperative cancellation, and `ThrottledProgress<SimilarPhotoProgressDto>`.
   - **SQLite Cache (`PerceptualHashCache`):** Keyed by `(VolumeId, RelativePath, SizeBytes, LastModifiedTicks, Algorithm)` so repeat scans skip already-hashed photos.
3. **Stage 3 — Hamming Distance Clustering (`SimpleDisk.Core.Duplicates.BkTree`):**
   - Pure C# BK-Tree in `SimpleDisk.Core` using `BitOperations.PopCount(hashA ^ hashB)` (`O(log N)` neighbor queries instead of `O(N^2)` pairwise comparison).
   - User-selectable sensitivity preset:
     - **Strict (Very Similar):** Hamming distance <= `4` (resized/re-compressed copies)
     - **Balanced (Default):** Hamming distance <= `8` (minor edits / burst shots)
     - **Loose (Broad Similarity):** Hamming distance <= `12` (clearly marked *"Review carefully"*)
   - Connected-components grouping produces `SimilarPhotoGroup`s with pairwise similarity % (`100 - (distance / 64.0 * 100)`).
4. **Stage 4 — Smart Photo Keeper Policy (`PhotoKeeperSuggestionPolicy` in `SimpleDisk.Core`):**
   - Ranks keeper preference deterministically:
     1. Highest resolution (`Width * Height`)
     2. Lossless/less-compressed format & larger file size (when resolution ties)
     3. Not inside `Downloads` / `WhatsApp` / `Temp` / `Copy` folders
     4. Earliest `LastModifiedUtc` (original capture)
   - Plain-English keeper reason (e.g., *"Suggested keeper: highest resolution (4032x3024 vs 1600x1200) in Pictures folder."*).

#### 4.16 UI & Safety (`DuplicateFinderPage`)
- Add a segmented tab switch at the top of `DuplicateFinderPage`: **Exact Duplicates (Byte-Identical)** | **Similar Photos (Visual Match)**.
- Side-by-side thumbnail strip per group (lazy-loaded scaled thumbnails with `DecodePixelWidth = 180` to keep memory bounded), displaying resolution, file size, similarity %, and Keeper badge.
- **Safety invariant:** Unlike exact duplicates, similar photos are **NEVER auto-selected** by default (or require explicit user click on *"Select Lower-Resolution Copies"*), and the UI + `SafeCleanupExecutor` enforce the same keeper safeguard (at least 1 photo per group remains unselected).

#### 4.17 Acceptance Criteria
- Decoding and hashing 2,000 JPEGs completes in < 15 seconds on a mid-range SSD with < 150 MB peak memory delta.
- Corrupt or truncated image files are logged and skipped without crashing the pipeline.
- Cloud-only OneDrive photos are skipped and never hydrated.
- Adding selected similar photos to Cleanup Basket routes through `SafeCleanupExecutor` with Dry-Run Preview first.

---

### Track 6 (Phase 14): Smart Folder Organizer (Downloads & Desktop)

#### 4.18 Problem Statement
Non-technical users' `Downloads` and `Desktop` folders accumulate hundreds of mixed PDFs, installers, images, and ZIPs. SimpleDisk should organize them safely with full transparency and one-click undo.

#### 4.19 Architecture & Safety Rules
- **Scope:** Strictly targets user-chosen non-protected folders (preset quick-picks for `%USERPROFILE%\Downloads` and `%USERPROFILE%\Desktop`, plus custom folder picker). Blocks any path where `IProtectedPathPolicy.IsProtected(path)` is true, plus drive roots (`C:\`, `D:\`) and folders containing `.git` / `*.sln` / `package.json` unless user confirms.
- **Zero Deletions:** The organizer **ONLY moves files within the same volume** (never deletes, never overwrites existing files — appends ` (2)`, ` (3)` on collision).
- **Rule Sets (`SimpleDisk.Core.Organizer`):**
  - Built-in rule templates:
    - *By Category* (`Documents/`, `Images/`, `Videos/`, `Audio/`, `Archives/`, `Installers/`, `Other/`) using existing `FileCategoryMap`.
    - *By Year-Month* (`2026-11/`, `2026-12/` based on `LastModifiedUtc`).
    - *Custom User Rules* (extension/filename pattern -> destination subfolder name, validated to stay strictly inside target root — blocks `..` traversal).
  - Ignores hidden/system files, `.crdownload`/`.part`/`.tmp` active downloads, `.lnk`/`.url` Desktop shortcuts (configurable, skipped by default on Desktop!), and subfolders.
- **Mandatory Dry-Run Preview & Persistent Undo Journal:**
  - `ISmartFolderOrganizer.BuildPlanAsync(targetFolder, ruleSet)` produces an `OrganizerPlan` listing every `(SourcePath -> DestinationPath, RuleReason, CollisionRenamed)`.
  - Executing a confirmed plan writes an `OrganizerBatchRecord` + per-file `OrganizerMoveEntry` rows into SQLite **before** each `IFileSystem.MoveFileSameVolume` call, updating status (`Pending` -> `Moved` / `Skipped` / `Failed` / `Undone`).
  - **One-Click Undo Batch:** `UndoBatchAsync(Guid batchId)` reverses every `Moved` entry in reverse order, verifies the destination file still exists and the original path is free (if occupied, avoids overwriting and reports conflict), and removes empty folders created by that batch.

#### 4.20 Acceptance Criteria
- Dry-Run preview shows exact before/after folder tree and file counts before moving a single byte.
- Organizing Desktop skips `.lnk` shortcuts by default so app icons aren't broken.
- Clicking **Undo Organization** restores all moved files to their exact original paths and cleans up newly created empty subfolders.
- Attempting to organize `C:\Windows`, `C:\Program Files`, or `C:\` is rejected by `IProtectedPathPolicy`.

---

### Track 7 (Phase 15 — v2.0): Side-by-Side Folder Comparison & Scheduled Background Scans

#### 4.21 Side-by-Side Folder Comparison (`IFolderComparisonService`)
- **Use Case:** Compare two arbitrary directories (e.g., `D:\Photos` vs `E:\Backup\Photos` on an external USB drive) to find missing files, outdated copies, and size differences.
- **Comparison Modes:**
  1. **Fast Metadata Mode (Default):** Compares relative path, `SizeBytes`, and `LastModifiedUtc` (with 2-second FAT32/exFAT timestamp tolerance!).
  2. **Deep SHA-256 Mode (Optional):** Hashes files with matching relative path & size when timestamps differ, reusing `IHashCacheStore`.
- **Classification (`FolderDiffStatus`):** `OnlyInLeft`, `OnlyInRight`, `ModifiedLeftNewer`, `ModifiedRightNewer`, `Identical`.
- **UI (`FolderComparePage`):** Dual-pane tree/list with filter chips (*Only Left*, *Only Right*, *Modified*, *Hide Identical*), summary header (`Left-only GB`, `Right-only GB`, `Changed count`), and safe actions (*Send redundant copy to Cleanup Basket*, *Export Diff CSV*). Read-only by default — never auto-syncs or overwrites without explicit action.

#### 4.22 Scheduled Background Scans & Storage Health Alerts
- **Design Choice:** Use **Windows Task Scheduler** (`schtasks` / COM `TaskScheduler` under current user's logon context, **no elevated Windows Service** and **no background daemon burning RAM 24/7**).
- **Execution Mode:**
  - Task invokes `SimpleDisk.exe --scheduled-scan --volume "<VolumeId>"`.
  - Headless execution acquires a separate mutex (`SimpleDisk-ScheduledScan`), skips silently if the interactive UI is actively scanning, runs a read-only low-priority (`ProcessPriorityClass.BelowNormal`) scan, saves `ScanRecord` + `ScanSnapshotRecord` to SQLite, evaluates `StorageInsightEngine`, and exits.
  - **Alerts:** If free space drops below user threshold (default `15%`) or Storage Health Score drops by >= `10` points since the previous snapshot, display a native Windows Toast notification (*"Drive C: is 88% full — 14.2 GB reclaimable. Click to review in SimpleDisk."*) — strictly informational, **never runs cleanup automatically**.
- **Settings UI:** Toggle in `SettingsPage` to enable/disable schedule (`Weekly` / `Monthly`, preferred day/time, target drives, low-space threshold %), plus *Run Test Scheduled Scan Now* and *Remove Windows Scheduled Task* buttons.

#### 4.23 Acceptance Criteria
- Side-by-side comparison handles FAT32/exFAT 2-second timestamp granularity without false "Modified" flags.
- Scheduled scan runs completely read-only, never launches a disruptive modal window, respects `asInvoker` user permissions, and cleanly removes its Windows Task Scheduler entry when disabled or when *Delete All Local Data* is clicked.

---

### Track 8 (Phase 16): Engineering Hardening, Infrastructure Tests & Release Packaging

#### 4.24 New Test Project: `tests/SimpleDisk.Infrastructure.Tests`
Closes the largest automated coverage gap (currently only `Core.Tests` and `Application.Tests` exist):
- **Real SQLite Integration Tests:** Run EF Core migrations + `SqliteDatabaseInitializer` against temp SQLite files (`SqliteSettingsService`, `SqliteScanHistoryStore`, `SqliteScanSnapshotStore`, `SqliteHashCacheStore`, `SqliteQuarantineStore`, plus new `SqlitePerceptualHashStore` and `SqliteOrganizerJournalStore`), verifying WAL mode, concurrent reads, and `ClearAllHistoryAndSettingsAsync`.
- **Real Temp-Sandbox Filesystem Tests:**
  - `FileSystemScanner` against real temp directories with nested folders, zero-byte files, long paths, read-only attributes, and mid-scan cancellation/disconnect probe.
  - `DuplicateDetector` end-to-end (exact size match -> partial hash -> full SHA-256 -> cache hit on 2nd run -> byte-for-byte verification).
  - `DriveCapabilityMapper` with mocked `RawDriveSnapshot` covering `BusTypeUsb`, `BusTypeNvme`, BitLocker locked volumes, optical media, and Volume GUIDs.
  - `SkiaImageHashDecoder` with generated in-memory PNG/JPEG fixtures (identical, resized, rotated, corrupt).

#### 4.25 Codebase Hygiene & Refactoring
- Rename [PlaceholderPageViewModels.cs](../src/SimpleDisk.Presentation/ViewModels/PlaceholderPageViewModels.cs) -> `ScanHistoryViewModel.cs`.
- Add `.gitattributes` enforcing consistent `LF` (or `CRLF` for `.ps1`/`.xaml`) line endings to eliminate the noisy 50-file CRLF warnings in `git status`.
- Keep `TreatWarningsAsErrors=true` and `0 warnings` across all projects including `SimpleDisk.Infrastructure.Tests`.

#### 4.26 Packaging & Installer Upgrade (`tools/build-release.ps1`)
- Add `-SelfContained` switch to [build-release.ps1](../tools/build-release.ps1) supporting:
  1. **Framework-Dependent ZIP** (small ~15 MB, requires .NET 10 Desktop Runtime) — existing default.
  2. **Self-Contained Portable ZIP** (`--self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true`) — zero runtime prerequisites for non-technical users.
  3. **Windows Installer (Inno Setup `.iss` script in `tools/installer/SimpleDisk.iss`)** — per-user install (`PrivilegesRequired=lowest`, no UAC required!), Start Menu shortcut, optional Explorer *"Scan with SimpleDisk"* context menu entry, and clean uninstaller.
- Generate `SHA256SUMS.txt` for every release artifact.

---

## 5. SQLite Schema Evolution (EF Core Migrations)

All schema changes are additive EF Core migrations in `SimpleDisk.Infrastructure.Persistence.Migrations`, automatically applied by `SqliteDatabaseInitializer` on startup:

### 5.1 `AppSettings` New Columns
| Column | Type | Default | Purpose |
|---|---|---|---|
| `Theme` | `TEXT(32)` | `"Dark"` | Existing column unlocked to `"Dark"`, `"Light"`, `"System"` |
| `EnableDeveloperCleanupRules` | `INTEGER` | `0` (`false`) | Opt-in gate for Phase 12 developer rules |
| `DeveloperArtifactStaleDays` | `INTEGER` | `30` | Inactivity threshold for `node_modules` / `bin` / `obj` / `target` |
| `SimilarPhotoSensitivity` | `INTEGER` | `8` | Default Hamming distance threshold (`4` / `8` / `12`) |
| `ScheduledScansEnabled` | `INTEGER` | `0` (`false`) | Phase 15 Task Scheduler opt-in |
| `ScheduledScanDayOfWeek` | `INTEGER` | `0` (Sunday) | Scheduled scan day |
| `ScheduledScanHourLocal` | `INTEGER` | `10` | Local hour (0–23) |
| `LowSpaceAlertThresholdPercent` | `INTEGER` | `15` | Toast alert trigger |

### 5.2 New Tables
1. **`PerceptualHashCache`**
   - PK: `(VolumeId, RelativePath, Algorithm)`
   - Columns: `SizeBytes`, `LastModifiedTicks`, `Hash64` (`INTEGER`), `ImageWidth`, `ImageHeight`, `UpdatedAtUtc`
   - Index on `VolumeId`
2. **`OrganizerBatches`**
   - PK: `Id` (`TEXT` GUID)
   - Columns: `ExecutedAtUtc`, `TargetFolderPath`, `RuleSetName`, `MovedCount`, `SkippedCount`, `FailedCount`, `IsDryRun`, `IsUndone`, `UndoneAtUtc`
3. **`OrganizerMoveEntries`**
   - PK: `Id` (`TEXT` GUID), FK `BatchId` -> `OrganizerBatches.Id` (`ON DELETE CASCADE`)
   - Columns: `SequenceOrder`, `SourcePath`, `DestinationPath`, `RuleReason`, `Status` (`Pending`, `Moved`, `Skipped`, `Failed`, `Undone`)
   - Index on `(BatchId, SequenceOrder)`

> **Privacy Requirement:** `Settings -> Delete All User Data` (`ClearAllHistoryAndSettingsAsync`) **must** wipe `PerceptualHashCache`, `OrganizerMoveEntries`, `OrganizerBatches`, and unregister any Windows Scheduled Task in addition to all v1.0 tables.

---

## 6. Navigation & UI Evolution

Update `AppPage` in [AppPage.cs](../src/SimpleDisk.Application/Models/AppPage.cs):
- Keep the existing 8 core pages clean and uncluttered in the primary sidebar group.
- Add an optional **Tools** divider in the left navigation rail for:
  - `FolderOrganizer = 8` (Phase 14)
  - `FolderCompare = 9` (Phase 15)
- Keep **Similar Photos** as a tab inside `DuplicateFinderPage` (avoiding sidebar bloat) and **Treemap + Search** inside `StorageAnalyzerPage`.

---

## 7. Key Architectural Decisions (ADRs)

| # | Decision | Rationale | Alternative Rejected |
|---|---|---|---|
| **ADR-9** | Use `DeviceIoControl(IOCTL_STORAGE_QUERY_PROPERTY)` with `dwDesiredAccess = 0` for bus type | Accurate USB/NVMe/SATA detection without UAC elevation; fast native P/Invoke | WMI (`MSFT_PhysicalDisk`) — slow, heavyweight dependency, inconsistent without elevation |
| **ADR-10** | Render Treemap with custom `DrawingContext` (`FrameworkElement`) | Renders 250+ tiles in < 5 ms with minimal memory and full hover/click/context-menu control | WPF `ItemsControl` + XAML `Border` templates (slow layout pass & high visual-tree overhead) |
| **ADR-11** | Use `SkiaSharp` (already bundled via LiveCharts2) for `dHash`/`pHash` image decoding | Zero new third-party NuGet dependencies; supports scaled decoding (`SKCodec`) and WebP/JPEG/PNG | `ImageSharp` (extra dependency + license considerations) or WPF `BitmapDecoder` (UI-thread/STA quirks) |
| **ADR-12** | Use `NamedPipeServerStream` (`CurrentUserOnly`) for single-instance focus activation | Secure per-user IPC, zero network sockets, extensible for future Explorer right-click folder arguments | `FindWindow` + `SetForegroundWindow` (fragile window title matching, cannot pass CLI args) |
| **ADR-13** | Use Windows Task Scheduler (user logon context) for scheduled scans | Zero background RAM/CPU when app is closed; native Windows visibility; no admin service required | Always-running Windows Service (requires UAC install, wastes idle memory, violates `asInvoker`) |
| **ADR-14** | Per-user Inno Setup installer (`PrivilegesRequired=lowest`) + self-contained ZIP | Works without admin rights; eliminates .NET 10 runtime friction for non-technical users | MSIX-only (requires paid code-signing certificate for sideloading without warnings) |

---

## 8. Global Verification & Release Gate

Before any phase is marked complete:
1. `dotnet build SimpleDisk.sln -m:1` -> **0 warnings, 0 errors** (`TreatWarningsAsErrors=true`).
2. `dotnet test SimpleDisk.sln --no-build -m:1` -> **100% passing** across `Core.Tests`, `Application.Tests`, and `Infrastructure.Tests`.
3. **Destructive-Path Audit:** Confirm zero new direct calls to `File.Delete` / `Directory.Delete` outside `SafeCleanupExecutor` -> `RealFileSystem`.
4. **Network Audit:** Confirm zero new `HttpClient` / socket calls anywhere in `src/`.
5. **Theme Audit:** Confirm zero hardcoded hex colors in any View `.xaml`.
6. **Smoke Test:** `SimpleDisk.exe --smoke-test` traverses every `AppPage` cleanly in both Dark and Light themes with zero fatal exceptions.
