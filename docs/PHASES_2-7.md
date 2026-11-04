# SimpleDisk — Phases 2 to 7 Specification

- **Phase 2:** Drive detection (`DriveDescriptor`, Win32 `GetVolumeInformationW`, arrival/removal polling) and read-only scanning (`FileSystemEnumerator`, compact `FolderNode` / `FileRecord` / `ExtensionTable` index, `ScanRecord` SQLite summary).
- **Phase 3:** Storage analysis (`IStorageAnalyzer`, `FileCategory` map, category usage, top-N folders, age buckets, extension breakdown, LiveCharts2 donut/bar charts, virtualized lazy folder tree, and virtualized Large Files DataGrid with in-memory cleanup basket).
- **Phase 4:** Exact duplicate detection (6-stage pipeline: candidate filter -> size group -> hard-link filter -> first/last 64 KB partial hash -> pooled SHA-256 -> optional byte verify, deterministic keeper suggestion, SQLite hash cache).
- **Phase 5:** Explainable allowlist-based cleanup recommendation engine (`IRecommendationRule`, `IRecommendationEngine`, user-space & removable-drive rule packs, Cleanup Assistant UI with "Why?" panel).
- **Phase 6:** Safe cleanup engine (`CleanupPlan`, dry-run preview, pre-flight re-validation, duplicate keeper safeguard, single choke-point `ICleanupExecutor`, Recycle Bin on fixed drives, `.SimpleDisk_Quarantine` on removable drives, restore & manual purge).
- **Phase 7:** Advanced intelligence & reports (compact folder snapshots, scan comparison, trend chart, rule-based storage insights, storage health breakdown, offline HTML/CSV report export with `%USERPROFILE%` anonymization, finalized Settings, 1M-file performance profiling).

