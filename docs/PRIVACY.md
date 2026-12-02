# SimpleDisk — Privacy Policy, License & Support

## 1. Privacy Policy (100% Local & Offline)
- **Zero Telemetry & Zero Network Calls:** SimpleDisk makes no outbound network connections, collects no analytics, and transmits no user data.
- **Local Storage Only:** All settings, scan summaries, snapshots, and SHA-256 hash cache entries are stored locally in `%LocalAppData%\SimpleDisk\simpledisk.db`.
- **Anonymized Reports:** Exported HTML and CSV reports replace `C:\Users\<Username>` with `%USERPROFILE%` by default.
- **Full Data Wipe:** Click **Delete All My Local Data & History** in **Settings** at any time to wipe all local SQLite tables.

## 2. Known Limitations (v1.0.0)
- Runs as a standard user (`asInvoker`); system-restricted folders requiring Administrator privileges are skipped and counted in the scan summary.
- Visual similar-photo comparison and automated folder organization rules are scheduled for post-v1 releases (`docs/POST_V1_BACKLOG.md`).

