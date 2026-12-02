# SimpleDisk — How to Run

## Prerequisites

| Requirement | Minimum | Notes |
|---|---|---|
| OS | Windows 10 (1903+) | Windows 11 recommended |
| .NET SDK | **10.0** | [Download .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0) |
| RAM | 512 MB free | 1 GB+ recommended for large drives |
| Disk | 100 MB for install | SQLite database auto-created on first run |

Verify your SDK version:
```
dotnet --version
```
You need `10.x.x`. If you see `9.x` or lower, install .NET 10 SDK.

---

## Quick Start (CLI)

```bash
# 1. Clone the repo
git clone https://github.com/your-org/SimpleDisk.git
cd SimpleDisk

# 2. Restore packages
dotnet restore SimpleDisk.sln

# 3. Run the app
dotnet run --project src/SimpleDisk.Presentation/SimpleDisk.Presentation.csproj
```

The window opens immediately. The SQLite database is created automatically on first launch — no setup or migration step required.

---

## Open in Visual Studio

1. Open **Visual Studio 2022** (v17.12+ for .NET 10 support)
2. File → Open → Project/Solution → select `SimpleDisk.sln`
3. Set startup project to **`SimpleDisk.Presentation`** (right-click → Set as Startup Project)
4. Press `F5` to run with debugger, or `Ctrl+F5` to run without

> If VS shows "Target framework not installed", open the Visual Studio Installer and add the **.NET 10.0** workload component.

---

## Open in JetBrains Rider

1. Open Rider → Open → select `SimpleDisk.sln`
2. In the run configuration dropdown (top right), select **`SimpleDisk.Presentation`**
3. Click Run or Debug

---

## Run Configurations

### Debug (default)
```bash
dotnet run --project src/SimpleDisk.Presentation/SimpleDisk.Presentation.csproj
```
Logs at `Information` level. Verbose output from EF Core is suppressed by default (see `appsettings.json`).

### Release
```bash
dotnet run --project src/SimpleDisk.Presentation/SimpleDisk.Presentation.csproj -c Release
```

### With verbose EF Core logging (troubleshooting DB issues)
Edit `src/SimpleDisk.Presentation/appsettings.json` temporarily:
```json
"Override": {
  "Microsoft.EntityFrameworkCore": "Information"
}
```

---

## Run the Tests

```bash
# All tests
dotnet test SimpleDisk.sln

# Tests only, verbose output
dotnet test SimpleDisk.sln --logger "console;verbosity=detailed"

# Single test project
dotnet test tests/SimpleDisk.Core.Tests/SimpleDisk.Core.Tests.csproj
dotnet test tests/SimpleDisk.Application.Tests/SimpleDisk.Application.Tests.csproj
```

Tests use **xUnit** + **FluentAssertions** + **NSubstitute**. No database or file system access required — all infrastructure is mocked.

---

## Build a Release Package

Use the included PowerShell script:

```powershell
# From the repo root — produces artifacts\release-1.0.0-win-x64\
.\tools\build-release.ps1

# Skip tests (faster iteration)
.\tools\build-release.ps1 -SkipTests

# Different version tag or runtime
.\tools\build-release.ps1 -Version "1.1.0" -Runtime "win-x86"
```

The output folder contains the `.exe`, all dependencies, `appsettings.json`, and a `SHA256SUMS.txt` checksum file.

To run the published build:
```
artifacts\release-1.0.0-win-x64\SimpleDisk.Presentation.exe
```

> The release is **framework-dependent** (`--self-contained false`). The target machine must have the .NET 10 Desktop Runtime installed.
> To make it self-contained (larger but no runtime dependency), edit the script and add `--self-contained true`.

---

## Where Data Is Stored

All data lives in `%LocalAppData%\SimpleDisk\` — nothing is written outside this folder.

| Path | Contents |
|---|---|
| `%LocalAppData%\SimpleDisk\simpledisk.db` | SQLite database (settings, scan history, duplicate hash cache, quarantine log, scan snapshots) |
| `%LocalAppData%\SimpleDisk\logs\simpledisk-.log` | Rolling Serilog log files (daily rotation, 7-day retention) |
| `<drive root>\.SimpleDisk_Quarantine\` | Quarantine folder created on removable drives only |

To open the logs folder from inside the app: **Settings → Diagnostics → Open Logs Folder**.

---

## Reset / Clean Local Data

To wipe all local data and start fresh:

**From the app:** Settings → Data Controls → Delete All User Data

**Manually:**
```powershell
Remove-Item "$env:LOCALAPPDATA\SimpleDisk" -Recurse -Force
```

The database is re-created automatically on the next launch.

---

## Troubleshooting

**"The application failed to start" / missing runtime**
Install the [.NET 10 Windows Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (not just the base runtime — WPF requires the Desktop Runtime).

**Window opens blank / white**
This is a WPF startup timing issue on some GPUs. Resize the window slightly to trigger a repaint, or update your graphics drivers.

**"Database is locked" error in logs**
Only one instance of SimpleDisk should run at a time. Check Task Manager for a stray `SimpleDisk.Presentation.exe` process and end it.

**Build error: `NU1701` package compatibility warning**
Already suppressed via `<NoWarn>$(NoWarn);NU1701</NoWarn>` in the csproj. If it appears at the solution level, run:
```bash
dotnet restore SimpleDisk.sln --ignore-failed-sources
```

**`dotnet run` opens no window**
Make sure you're targeting the Presentation project, not a class library project. Only `SimpleDisk.Presentation` has `<OutputType>WinExe</OutputType>`.

---

## Project Layout

```
SimpleDisk.sln
├── src/
│   ├── SimpleDisk.Core/            # Domain models, enums, policies (no dependencies)
│   ├── SimpleDisk.Application/     # Services, recommendation rules, insight engine
│   ├── SimpleDisk.Infrastructure/  # EF Core + SQLite, file system scanner, duplicate detector
│   └── SimpleDisk.Presentation/    # WPF UI, ViewModels, App.xaml.cs (composition root)
├── tests/
│   ├── SimpleDisk.Core.Tests/
│   └── SimpleDisk.Application.Tests/
├── tools/
│   └── build-release.ps1
└── docs/
```

Dependency flow: `Presentation` → `Application` → `Core` ← `Infrastructure`
Infrastructure depends on Core and Application abstractions only — never on Presentation.
