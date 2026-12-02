---
name: desktop-apps
description: Use when building desktop applications with Tauri, Electron, .NET (WPF/WinUI/MAUI), SwiftUI for macOS, Qt or Flutter desktop. Covers choosing a stack, process and security model, IPC, native integration, auto-update, code signing, packaging and testing.
---

# Desktop Applications

## Choosing a stack
| Situation | Choice |
|-----------|--------|
| Web team, small binary, strong security defaults | **Tauri 2** (Rust core plus the system webview; about 10 MB) |
| Web team, needs Chromium consistency or a huge npm ecosystem | **Electron** (larger binary, more to harden) |
| Windows-first, enterprise | .NET (WinUI 3 / WPF), or MAUI for cross-platform |
| macOS-first, native feel | SwiftUI + AppKit |
| One codebase across mobile and desktop | Flutter desktop |
| Heavy native UI or C++ codebase | Qt |

## Security model (web-based desktop apps)
- **Electron:** `contextIsolation: true`, `nodeIntegration: false`, `sandbox: true`. Expose a minimal,
  typed API through `contextBridge` in the preload script, and validate every IPC message in main. Never
  load remote content with Node access. Set a strict CSP. Check `will-navigate` and
  `setWindowOpenHandler` so the app can't navigate to arbitrary URLs.
- **Tauri:** use **capabilities/permissions** to allow-list exactly the commands and paths each window
  can reach, validate command arguments in Rust, and scope filesystem access.
- Treat the renderer as untrusted. Put privileged operations (filesystem, shell, credentials) behind
  narrow, validated commands. Store secrets in the OS keychain (Keychain, Credential Manager, libsecret).

## Architecture
Keep core logic in a testable layer (Rust crate, TS package, .NET library) separate from the UI shell.
Make IPC contracts typed and versioned. Run long work off the UI thread and report progress. Persist
window state and support multiple windows if needed.

## Native integration
Use OS conventions: menus (with the macOS app menu), keyboard shortcuts (Cmd vs Ctrl), tray icons,
notifications, file associations, deep links (custom protocol), drag and drop, and dark mode via system
theme. Store data in the right OS directories (`app.getPath('userData')`, Tauri `path` APIs), never
next to the executable.

## Distribution
- **Code signing is mandatory:** Apple Developer ID plus notarisation on macOS, and Authenticode (EV or
  Azure Trusted Signing) on Windows. Unsigned apps trigger scary warnings and SmartScreen blocks.
- Auto-update over HTTPS with signed update artefacts (electron-updater, the Tauri updater, Sparkle,
  MSIX). Use staged rollouts and keep the ability to roll back.
- Build installers per platform in CI on each OS's runner: dmg/pkg, msi/msix/nsis, AppImage/deb/rpm or
  Flatpak.
- Send crash reports (Sentry) with symbols uploaded.

## Testing
Unit-test the core layer. Test IPC handlers with fake inputs, including malicious ones. Run E2E with
Playwright (Electron support) or WebdriverIO (Tauri). Smoke-test the **packaged, signed** build on each
OS before release, because dev builds hide signing, path and permission bugs.
