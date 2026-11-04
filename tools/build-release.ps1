<#
.SYNOPSIS
    Reproducible release build script for SimpleDisk v1.0.0 (.NET 10 LTS).
#>
param(
    [string]$Version = "1.0.0",
    [string]$Runtime = "win-x64",
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $RepoRoot

Write-Host "=== SimpleDisk Release Builder v$Version ($Runtime) ===" -ForegroundColor Cyan

# 1. Build & Test
Write-Host "[1/3] Building solution in Release configuration..." -ForegroundColor Yellow
dotnet build SimpleDisk.sln -c Release -m:1

if (-not $SkipTests) {
    Write-Host "[2/3] Running automated test suite..." -ForegroundColor Yellow
    dotnet test SimpleDisk.sln -c Release --no-build -m:1
}

# 2. Publish Portable Package
$DistDir = Join-Path $RepoRoot "artifacts\release-$Version-$Runtime"
if (Test-Path $DistDir) {
    Remove-Item -Path $DistDir -Recurse -Force
}
New-Item -ItemType Directory -Path $DistDir | Out-Null

Write-Host "[3/3] Publishing SimpleDisk.Presentation ($Runtime)..." -ForegroundColor Yellow
dotnet publish src\SimpleDisk.Presentation\SimpleDisk.Presentation.csproj `
    -c Release `
    -r $Runtime `
    --self-contained false `
    -o $DistDir `
    -m:1

# Generate SHA256SUMS.txt
$SumsFile = Join-Path $DistDir "SHA256SUMS.txt"
Get-ChildItem -Path $DistDir -File -Filter "*.exe" | ForEach-Object {
    $hash = (Get-FileHash -Path $_.FullName -Algorithm SHA256).Hash
    "$hash  $($_.Name)" | Out-File -FilePath $SumsFile -Append -Encoding utf8
}

Write-Host "Release artifacts ready at: $DistDir" -ForegroundColor Green
