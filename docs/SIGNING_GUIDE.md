# SimpleDisk — Code Signing & Release Guide (`HUMAN REQUIRED` for Production Certificate)

## 1. Why Code Signing Matters
Unsigned Windows executables trigger Microsoft Defender SmartScreen warnings. Signing SimpleDisk (`SimpleDisk.Presentation.exe`) and its installer with an OV or EV Code Signing Certificate (or Azure Trusted Signing) establishes publisher identity.

## 2. Signing via Environment Variables (Never Commit Secrets)
`tools/build-release.ps1` checks for the following optional environment variables:
- `SIMPLEDISK_SIGN_PFX_PATH`: Path to your `.pfx` certificate outside the repository.
- `SIMPLEDISK_SIGN_PFX_PASSWORD`: Password for the `.pfx` certificate.
- `SIMPLEDISK_TIMESTAMP_URL`: RFC 3161 timestamp server (default: `http://timestamp.digicert.com`).

If `SIMPLEDISK_SIGN_PFX_PATH` is not set, `tools/build-release.ps1` produces unsigned release archives and generates `SHA256SUMS.txt`.

