# State — updated 2026-12-02 21:03

## Current Goal
Deliver the SimpleDisk v1.5 / v2.0 upgrades defined in `docs/SPEC_V1_5.md` (Phases 9–16) while preserving all v1.0 safety invariants (`asInvoker`, zero network calls, `SafeCleanupExecutor` single deletion choke-point, `SimpleDisk.Core` zero NuGet dependencies, 0 build warnings).

## Done (this goal)
- [x] Authored `docs/SPEC_V1_5.md` covering all 8 upgrade tracks (Phases 9–16), SQLite schema evolution, and ADRs 9–14
- [x] **Phase 9:** Win32 `IOCTL_STORAGE_QUERY_PROPERTY` bus detection, `GetVolumeNameForVolumeMountPointW` Volume GUIDs, bus-aware scanner parallelism, `WM_DEVICECHANGE` debounced hotplug hook, and Dashboard bus badges
- [x] **Phase 10:** Pure Core `SquarifiedTreemapLayout` + `FileSearchQuery`, zero-I/O `InMemoryFileSearchService`, `DrawingContext` `TreemapCanvas`, and debounced `Ctrl+F` global file search on `StorageAnalyzerPage`
- [x] Installed SeniorDev kit (`.agents/`, `.notebook/`) into `SimpleDisk` and populated notebook state, ADRs, learnings, and test logs

## In Progress
- [ ] Ready to begin **Phase 11** (Dark / Light / System Theme Switching + Single-Instance Named-Pipe Window Activation)

## Next (top 3)
1. **Phase 11:** Unlock `AppSettings.Theme` (`Dark`/`Light`/`System`), split `DesignTokens` (`DynamicResource` + live `ChartPalette`), and wire `CurrentUserOnly` named-pipe single-instance focus activation
2. **Phase 12:** Add opt-in developer cleanup rules (`node_modules`, `.NET` `bin`/`obj`, Rust `target`, NuGet/npm/pnpm/Yarn/pip/Cargo/Gradle caches)
3. **Phase 13:** Implement Perceptual Similar Photo Finder (`dHash`/`pHash` via SkiaSharp, BK-Tree clustering, SQLite `PerceptualHashCache`)

## Blockers / Open Questions
- None

## Noticed (out of scope — do not fix in passing)
- `git status` shows pre-existing uncommitted work across ~53 files with LF/CRLF line-ending warnings (scheduled for Phase 16 `.gitattributes` cleanup)
- `src/SimpleDisk.Presentation/ViewModels/PlaceholderPageViewModels.cs` still holds `ScanHistoryViewModel` (scheduled for Phase 16 rename)

## Last Verification
Logged via `seniordev-notebook` (`run_tests`) — `dotnet build SimpleDisk.sln -m:1` (0 warnings, 0 errors) & `dotnet test SimpleDisk.sln --no-build -m:1` (97/97 passed: 78 Core + 19 Application) & `SimpleDisk.exe --smoke-test` (exit code 0).
