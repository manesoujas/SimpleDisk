# SimpleDisk — Phase 8 Specification (Testing, Hardening and Release)

- **8A — Test Hardening:** Coverage audit (≥85% Core/Application, 100% destructive path), safety invariant tests, fault-injection tests, property-style tests, performance regression benchmarks (`docs/PERFORMANCE.md`), EF Core migration tests, UI DI/navigation smoke tests (`docs/TEST_REPORT.md`).
- **8B — Security & Privacy Review:** Destructive choke-point audit, path handling/TOCTOU review, privacy/zero-network verification, vulnerability & CycloneDX SBOM generation, data-at-rest & non-admin verification (`docs/SECURITY_REVIEW.md`).
- **8C — Compatibility & Real-World Test Plan (HUMAN REQUIRED):** `docs/MANUAL_TEST_MATRIX.md` across Windows 10/11, DPI scales, and drive types (NTFS, exFAT, FAT32, BitLocker, write-protected USB, network, long paths, OneDrive placeholders).
- **8D — Packaging & Installer:** Velopack (`win-x64` self-contained ReadyToRun), SemVer `1.0.0-rc.1`, `tools/build-release.ps1`, first-run welcome screen, strict opt-in update check, GitHub Actions CI/Release workflows.
- **8E — Code Signing & SmartScreen Readiness (HUMAN REQUIRED):** Optional/env-driven `signtool` RFC 3161 signing in `tools/build-release.ps1`, `docs/SIGNING_GUIDE.md`, VirusTotal checklist step.
- **8F — User-Facing Documentation & Policies:** Final `README.md`, `docs/USER_GUIDE.md`, `docs/FAQ.md`, `docs/PRIVACY.md`, `docs/LICENSE_NOTICE.md`, `docs/KNOWN_ISSUES.md`, `docs/SUPPORT.md`, and "Copy diagnostic info" button.
- **8G — Release Candidate & Final Verification:** Build `1.0.0-rc.1`, run full test & security suite, update `docs/RELEASE_NOTES_1.0.0.md` and `docs/RELEASE_CHECKLIST.md`.
- **8H — Handover:** `docs/HANDOVER.md` and `docs/POST_V1_BACKLOG.md`.

