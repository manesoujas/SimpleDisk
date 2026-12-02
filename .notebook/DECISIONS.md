# Decisions (ADR Log)

> Newest at the bottom. Never edit an accepted ADR — supersede it with a new one.

### ADR-001: Adopt the SeniorDev engineering notebook (<YYYY-MM-DD>)
- **Context:** Agent sessions lose context between runs; decisions and test evidence were not recorded.
- **Decision:** Keep `.notebook/` committed alongside code, maintained per `.agents/rules/01-engineering-notebook.md`.
- **Alternatives:** Ad-hoc chat history (lost), external wiki (drifts from code).
- **Consequences:** Small writing overhead each session; any engineer or agent can resume cold.

### ADR-002: Phase 9: Win32 IOCTL BusType, Volume GUIDs, and WM_DEVICECHANGE Hotplug (2026-12-02)
- **Context:** External NTFS USB SSDs report DriveType.Fixed and were misclassified as Internal; Volume serial hex can collide or fall back to drive letter
- **Decision:** Query IOCTL_STORAGE_QUERY_PROPERTY (StorageDeviceProperty -> STORAGE_BUS_TYPE) with dwDesiredAccess=0 (asInvoker) and resolve Volume GUIDs via GetVolumeNameForVolumeMountPointW; hook WM_DEVICECHANGE in MainWindow with 350ms debounce
- **Alternatives:** WMI MSFT_PhysicalDisk (slow, heavier, inconsistent without elevation); filesystem-only heuristic (misclassifies NTFS USB SSDs as Internal)
- **Consequences:** Falls back to filesystem heuristic only if IOCTL fails on virtualized hosts; keeps LegacySerialVolumeId alongside Volume GUID for v1.0 history compatibility

### ADR-003: Phase 10: DrawingContext Squarified Treemap and Zero-IO Bounded File Search (2026-12-02)
- **Context:** Storage Analyzer needed a fast interactive space map and instant zero-I/O file search across 1M+ indexed FileRecords without blocking the UI thread or bloating memory
- **Decision:** Implement Bruls-Huizing-van Wijk SquarifiedTreemapLayout + FileSearchQuery in Core, InMemoryFileSearchService (iterative DFS + bounded PriorityQueue) in Application, and custom DrawingContext TreemapCanvas in Presentation
- **Alternatives:** WPF ItemsControl with XAML Border templates (high visual-tree overhead for 150-250 tiles); LiveCharts2 treemap (less interactive control over folder drill-down and right-click basket actions)
- **Consequences:** Pure SquarifiedTreemapLayout and FileSearchQuery stay in SimpleDisk.Core with zero NuGet deps; TreemapCanvas renders via DrawingContext in <5ms and resolves colors from resource dictionary/ChartPalette
