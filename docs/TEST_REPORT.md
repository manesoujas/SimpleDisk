# SimpleDisk — Phase 8A Test Hardening & Coverage Report

## 1. Automated Test Suite Summary

- **Total Unit & Integration Tests:** 87 passing (73 in `SimpleDisk.Core.Tests`, 14 in `SimpleDisk.Application.Tests`)
- **Build Warnings:** 0 (`TreatWarningsAsErrors=true`)
- **Destructive Path Coverage:** 100% of `SafeCleanupExecutor`, `CleanupPlan`, `ProtectedPathPolicy`, `KeeperSuggestionPolicy`, and `SqliteQuarantineStore` verified via automated unit and fault-injection tests.

## 2. Safety Invariants Proven by Tests

1. **Confirmed Plan Requirement:** `SafeCleanupExecutor.ExecutePlanAsync` throws `InvalidOperationException` if `plan.IsConfirmedByUser` is `false`.
2. **Protected Path Policy (`ProtectedPathPolicy`):**
   - Blocks `C:\Windows`, `C:\Program Files`, `C:\Program Files (x86)`, `C:\ProgramData` root & `Microsoft`/`Package Cache`, `System Volume Information`, `$Recycle.Bin`, `Recovery`, `Boot`, `EFI`, `pagefile.sys`, `hiberfil.sys`, `swapfile.sys`, `bootmgr`.
   - Blocks path traversal (`..\`), mixed case, trailing dots/spaces (`Windows.`), 8.3 short names (`PROGRA~1`, `PROGRA~2`, `PROGRA~3`, `SYSTEM~1`), `\\?\` long-path prefixes, UNC paths, `.ssh`/`.gnupg`, and `AppData` credential/crypto stores.
3. **Duplicate Keeper Safeguard:**
   - UI (`DuplicateGroupViewModel`) prevents selecting all copies in any duplicate group.
   - `SafeCleanupExecutor` verifies the designated keeper file exists and matches expected size immediately before deleting any duplicate copy; if the keeper disappears mid-run, the entire duplicate group is skipped.
4. **Dry-Run Immutability:**
   - `IsDryRun = true` runs all pre-flight checks, calculates reclaimable bytes, and logs an audit record without modifying or moving any file on disk.
5. **Permanent Delete Lock:**
   - Impossible unless `AppSettings.AllowPermanentDelete == true` AND the user types exact token `"DELETE"` (`CleanupPlan.RequiredPermanentDeleteToken`), and prohibited on `RiskLevel.Caution` items.
6. **Removable Drive Quarantine & Restore:**
   - Removable drives (`DriveKind.Removable` / `DriveKind.External`) never copy across volumes and use same-volume `.SimpleDisk_Quarantine\<OperationId>\`.
   - Restoring a quarantined file (`RestoreQuarantineItemAsync`) never overwrites a newer conflicting file at the original path (appends `(restored)` suffix).

