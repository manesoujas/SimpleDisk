<#
.SYNOPSIS
    Reproducible release build script for SimpleDisk v1.0.0 (.NET 10 LTS).

.DESCRIPTION
    Builds, tests, and publishes SimpleDisk for Windows.
    Produces either a framework-dependent package (small, requires .NET Runtime installed)
    or a self-contained single-EXE package (larger, runs on any Windows machine).

.PARAMETER Version
    Semantic version string embedded in the binaries. Default: 1.0.0

.PARAMETER Runtime
    RID target. Use "win-x64" (default), "win-x86", or "win-arm64".

.PARAMETER SelfContained
    Publish as self-contained (bundles .NET Runtime). Default: false.
    Use -SelfContained to produce a portable EXE that runs without the .NET Runtime.

.PARAMETER SingleFile
    Bundle everything into one .exe. Only valid when -SelfContained is set. Default: false.

.PARAMETER SkipTests
    Skip automated tests. Not recommended for release builds.

.EXAMPLE
    # Framework-dependent (requires .NET 10 Runtime on target machine — smallest output):
    .\tools\build-release.ps1

    # Self-contained, single-file EXE (no runtime required — largest, most portable):
    .\tools\build-release.ps1 -SelfContained -SingleFile

    # ARM64 self-contained for Surface Pro X:
    .\tools\build-release.ps1 -Runtime win-arm64 -SelfContained
#>
param(
    [string]$Version    = "1.0.0",
    [string]$Runtime    = "win-x64",
    [switch]$SelfContained,
    [switch]$SingleFile,
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $RepoRoot

$Stamp = if ($SelfContained) { "sc" } else { "fd" }
$ArtifactLabel = "release-$Version-$Runtime-$Stamp"

Write-Host ""
Write-Host "=== SimpleDisk Release Builder ===" -ForegroundColor Cyan
Write-Host "  Version       : $Version"
Write-Host "  Runtime       : $Runtime"
Write-Host "  SelfContained : $SelfContained"
Write-Host "  SingleFile    : $SingleFile"
Write-Host "  SkipTests     : $SkipTests"
Write-Host ""

# ── 1. Full Release Build ─────────────────────────────────────────────────────
Write-Host "[1/4] Building solution in Release configuration..." -ForegroundColor Yellow
dotnet build SimpleDisk.sln -c Release -m:1 /p:Version=$Version

# ── 2. Automated Tests ────────────────────────────────────────────────────────
if (-not $SkipTests) {
    Write-Host "[2/4] Running automated test suite..." -ForegroundColor Yellow
    dotnet test SimpleDisk.sln -c Release --no-build -m:1 --logger "console;verbosity=minimal"
} else {
    Write-Host "[2/4] Tests skipped (-SkipTests)." -ForegroundColor DarkYellow
}

# ── 3. Publish ────────────────────────────────────────────────────────────────
$DistDir = Join-Path $RepoRoot "artifacts\$ArtifactLabel"
if (Test-Path $DistDir) {
    Remove-Item -Path $DistDir -Recurse -Force
}
New-Item -ItemType Directory -Path $DistDir | Out-Null

Write-Host "[3/4] Publishing SimpleDisk ($Runtime, SelfContained=$SelfContained)..." -ForegroundColor Yellow

$PublishArgs = @(
    "publish"
    "src\SimpleDisk.Presentation\SimpleDisk.Presentation.csproj"
    "-c", "Release"
    "-r", $Runtime
    "-o", $DistDir
    "-m:1"
    "/p:Version=$Version"
    "/p:AssemblyVersion=$Version.0"
    "/p:FileVersion=$Version.0"
    "/p:InformationalVersion=$Version"
)

if ($SelfContained) {
    $PublishArgs += "--self-contained", "true"
    $PublishArgs += "/p:PublishReadyToRun=true"
    if ($SingleFile) {
        $PublishArgs += "/p:PublishSingleFile=true"
        $PublishArgs += "/p:IncludeNativeLibrariesForSelfExtract=true"
    }
} else {
    $PublishArgs += "--self-contained", "false"
    $PublishArgs += "/p:PublishReadyToRun=true"
}

& dotnet @PublishArgs

# ── 4. Package & Integrity ────────────────────────────────────────────────────
Write-Host "[4/4] Computing SHA-256 checksums and creating release archive..." -ForegroundColor Yellow

$SumsFile = Join-Path $DistDir "SHA256SUMS.txt"
if (Test-Path $SumsFile) { Remove-Item $SumsFile }

# Hash every file in the distribution directory
Get-ChildItem -Path $DistDir -File -Recurse | Sort-Object FullName | ForEach-Object {
    $relative = $_.FullName.Substring($DistDir.Length + 1).Replace('\', '/')
    $hash = (Get-FileHash -Path $_.FullName -Algorithm SHA256).Hash
    "$hash  $relative" | Out-File -FilePath $SumsFile -Append -Encoding utf8NoBOM
}

# Create a zip archive of the entire distribution directory
$ZipPath = Join-Path (Split-Path $DistDir -Parent) "$ArtifactLabel.zip"
if (Test-Path $ZipPath) { Remove-Item $ZipPath }
Compress-Archive -Path "$DistDir\*" -DestinationPath $ZipPath -CompressionLevel Optimal

$ZipHash = (Get-FileHash -Path $ZipPath -Algorithm SHA256).Hash
Write-Host ""
Write-Host "Release artifacts:" -ForegroundColor Green
Write-Host "  Directory : $DistDir"
Write-Host "  Archive   : $ZipPath"
Write-Host "  SHA-256   : $ZipHash"
Write-Host ""
Write-Host "To run: $DistDir\SimpleDisk.exe" -ForegroundColor Cyan
