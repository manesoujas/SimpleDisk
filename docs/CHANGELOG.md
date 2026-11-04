# Changelog

## [1.0.0] — Phases 1 to 8 Complete

### Added
- **Phase 1 (Foundation & Shell):** 4-layer modular monolith (`Core`, `Application`, `Infrastructure`, `Presentation`), locked charcoal + electric blue design tokens (`DesignTokens.xaml`), SQLite settings persistence, Serilog rolling logs, and global exception handling.
- **Phase 2 (Drive Detection & Scanning):** Win32 volume serial & capability detection (`Win32VolumeInterop`), hot-plug watcher, `FileSystemEnumerator` scanner (`FileSystemScanner`), bottom-up `FolderNode` index, `ProtectedPathPolicy`, and `tools/CreateTestSandbox.ps1`.
- **Phase 3 (Storage Analyzer & Large Files):** Single-pass `StorageAnalyzer`, `LiveCharts2` category donut & top-folder bar charts, lazy-loaded folder explorer with breadcrumb navigation, age buckets, extension table, `LargeFilesViewModel`, and `InMemoryCleanupBasket`.
- **Phase 4 (Duplicate Finder):** 6-stage `DuplicateDetector`, `Win32HardLinkDetector`, `SqliteHashCacheStore`, `KeeperSuggestionPolicy`, and `DuplicateFinderPage` with keeper badges and UI safeguard preventing selection of all copies in any group.
- **Phase 5 (Junk Files & Recommendations Engine):** `RecommendationEngine` and 13 allowlist rules with `Safe`/`Review`/`Caution` risk ratings and plain-English `Reason` and `ImpactIfRemoved` explanations on `JunkFilesPage`.
- **Phase 6 (Safe Cleanup Assistant, Quarantine & Restore):** Single destructive choke-point `SafeCleanupExecutor`, confirmed `CleanupPlan`, Dry-Run preview mode, Recycle Bin integration (`RealFileSystem`), same-volume `.SimpleDisk_Quarantine` (`SqliteQuarantineStore`), and Quarantine Restore/Purge UI on `CleanupAssistantPage`.
- **Phase 7 (Scan History, Insights, Trends & Offline Reports):** `StorageInsightEngine` (0–100 Health Score, explainable Dashboard Insights, two-snapshot comparison), `SqliteScanSnapshotStore`, `ReportExporter` (offline HTML/CSV with `%USERPROFILE%` anonymization), and `IFeatureGate`.
- **Phase 8 (Testing, Hardening & Release):** 87 automated unit/integration/safety-invariant tests, path-traversal hardening in `ProtectedPathPolicy`, security & privacy audit (`docs/SECURITY_REVIEW.md`), user documentation (`docs/USER_GUIDE.md`), and `tools/build-release.ps1`.
