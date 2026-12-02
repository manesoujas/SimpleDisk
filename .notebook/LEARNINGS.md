# Learnings

> Reusable rules distilled from experience. Format: **Always/Never X because Y** (source).
> Scan this before starting work.

## Codebase
- Always check FileCategoryMap.cs before asserting file categories in tests because .iso/.img/.dmg are classified as FileCategory.Installers (not Archives), and the fallback enum member is FileCategory.SystemOther. (Phase 10) [2026-12-02]

## Tooling
- Always make private helper methods returning Comparer<T> return the concrete Comparer<T> type and make ViewModels holding CancellationTokenSource implement IDisposable, because Directory.Build.props enforces TreatWarningsAsErrors with latest-recommended Roslyn analyzers (CA1859, CA1001, CA1822). (Phase 10) [2026-12-02]

## Process
- 
