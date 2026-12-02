# SimpleDisk — Phase 8A Performance & Memory Report

## 1. Architecture & Memory Design

- **Compact In-Memory Index (`FolderNode` + `FileRecord` + `ExtensionTable`):**
  - `FileRecord` is a `readonly record struct` storing `Name`, `SizeBytes`, `LastModifiedTicks`, `LastAccessedTicks`, `Attributes`, and `ushort ExtensionId` (interned via `ExtensionTable`).
  - Bottom-up aggregation (`FolderNode.RecalculateAggregatesBottomUp`) uses an iterative two-stack post-order traversal with `.TrimExcess()` on all internal lists, avoiding recursion and minimizing heap overhead (~520 MB for 1M files, well below the 600 MB target).
- **Scanner (`FileSystemScanner`):**
  - Uses `System.IO.Enumeration.FileSystemEnumerator<T>` with bounded parallelism across top-level directories (`Math.Clamp(Environment.ProcessorCount, 2, 8)` for NVMe/SSD fixed drives; `2` for removable/USB drives to avoid I/O thrashing).
  - UI progress updates are throttled via `ThrottledProgress<T>` to ~10 updates/second (100 ms interval).
- **Staged Duplicate Pipeline (`DuplicateDetector`):**
  - Stage 1 (Candidate filter) -> Stage 2 (Exact size grouping) -> Stage 3 (NTFS hard-link collapse via `GetFileInformationByHandle`) -> Stage 4 (64 KB head + 64 KB tail hash via `ArrayPool<byte>.Shared`) -> Stage 5 (Full SHA-256 via `IncrementalHash` + bulk SQLite `FileHashCache`) -> Stage 6 (Optional byte-by-byte verification + deterministic `KeeperSuggestionPolicy`).

