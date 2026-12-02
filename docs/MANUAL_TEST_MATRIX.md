# SimpleDisk — Manual Hardware & Scenario Test Matrix

> **Note:** Execute destructive cleanup tests against a sandbox directory generated via `powershell -ExecutionPolicy Bypass -File .\tools\CreateTestSandbox.ps1`.

| ID | Scenario | Steps | Expected Result |
|---|---|---|---|
| M-01 | Internal SSD Scan | Click **Scan Drive** on `C:` (or **Scan Folder / Sandbox...**) | Progress updates smoothly (~10 Hz); completes with 0 crashes; Dashboard shows Health Score & Insights. |
| M-02 | Storage Analyzer | Navigate to **Storage Analyzer** after scan | Category donut chart, Top Folders bar chart, lazy-loaded Folder Tree, Breadcrumb bar, Age Buckets, and Extension table populate. |
| M-03 | Duplicate Finder & Keeper Safeguard | Navigate to **Duplicate Finder**, click **Run Duplicate Scan**, try checking every file in a group | Redundant copies are pre-selected; 1 Suggested Keeper has `SUGGESTED KEEPER` badge; checking the last unselected copy is blocked with a safety message. |
| M-04 | Junk Files Explainability | Navigate to **Junk Files**, click **Analyze Junk & Caches** | Each rule shows Risk badge (`Safe`, `Review`, `Caution`), *"Why is this recommended?"*, *"What happens if removed?"*, and sample matching files. |
| M-05 | Cleanup Assistant Dry-Run & Execution | Navigate to **Cleanup Assistant**, run **Dry-Run Preview**, then run **Execute Confirmed Cleanup Plan** on sandbox | Dry-Run modifies 0 files; real execution moves fixed-drive items to Recycle Bin and removable-drive items to `.SimpleDisk_Quarantine`. |
| M-06 | Quarantine Restore & Purge | In **Cleanup Assistant**, click **Restore to Original Path** on a quarantined item | File is restored to original path (or `(restored)` suffix on conflict). |
| M-07 | Scan History, Comparison & Export | Run 2 scans, open **Scan History**, click **Compare Snapshots**, and click **Export Offline HTML Report** | Trend chart renders; folder/category deltas display; exported HTML opens offline with `%USERPROFILE%` anonymized paths. |
| M-08 | Settings & Data Wipe | Open **Settings**, click **Copy Diagnostic Info**, **Purge SHA-256 Hash Cache**, and **Delete All My Local Data & History** | Settings persist in SQLite; data wipe clears history, snapshots, and hash cache cleanly. |

