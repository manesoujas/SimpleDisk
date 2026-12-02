# SimpleDisk — User Guide & FAQ

## 1. Quick Start
1. **Scan a Drive or Folder:** Open **Dashboard** and click **Scan Drive** on any internal or USB volume (or click **Scan Folder / Sandbox...** to scan a specific directory).
2. **Explore Storage:** Open **Storage Analyzer** to inspect categories, top folders, file ages, and the lazy-loaded folder tree.
3. **Find Exact Duplicates:** Open **Duplicate Finder** and click **Run Duplicate Scan** to run the 6-stage SHA-256 duplicate pipeline.
4. **Inspect Junk & Caches:** Open **Junk Files** to see allowlist-based temporary files, browser caches, and crash dumps with plain-English explanations.
5. **Preview & Clean Safely:** Open **Cleanup Assistant** to run a **Dry-Run Preview** first, then execute your confirmed cleanup plan.

## 2. How Safety Levels Work
- **Safe (Green):** Rebuildable caches and temp files; pre-selected by default.
- **Review (Amber):** Old installers, downloads, duplicates, and large files; **never** pre-selected automatically.
- **Caution (Red):** Crash dumps, `.bak`/`.old` backups; requires checking explicit Caution confirmation.

## 3. Recycle Bin vs. Removable Quarantine
- **Internal Fixed Drives:** Files move to the Windows Recycle Bin so you can restore them anytime from Windows Explorer.
- **Removable / USB Drives:** Files move to `.SimpleDisk_Quarantine` on the **same volume** (instant move, zero cross-drive copying) and can be restored from **Cleanup Assistant**.

