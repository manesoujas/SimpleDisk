<#
.SYNOPSIS
    Creates a safe temporary sandbox folder tree for testing SimpleDisk scanning, duplicates, large files, and junk rules.
.DESCRIPTION
    Never touches real user folders. Creates a synthetic directory structure under $env:TEMP\SimpleDisk_Sandbox (or a custom path).
#>
param(
    [string]$TargetRoot = (Join-Path $env:TEMP "SimpleDisk_TestSandbox")
)

$ErrorActionPreference = "Stop"

if (Test-Path $TargetRoot) {
    Write-Host "Removing existing sandbox at $TargetRoot..." -ForegroundColor Yellow
    Remove-Item -Path $TargetRoot -Recurse -Force
}

Write-Host "Creating SimpleDisk test sandbox at $TargetRoot..." -ForegroundColor Cyan
New-Item -ItemType Directory -Path $TargetRoot -Force | Out-Null

# 1. Documents & Duplicate files
$docsDir = Join-Path $TargetRoot "Documents\Projects"
$downloadsDir = Join-Path $TargetRoot "Downloads"
New-Item -ItemType Directory -Path $docsDir -Force | Out-Null
New-Item -ItemType Directory -Path $downloadsDir -Force | Out-Null

$duplicatePayload = "SimpleDisk duplicate verification payload " * 4096 # ~172 KB
[System.IO.File]::WriteAllText((Join-Path $docsDir "QuarterlyReport_Final.txt"), $duplicatePayload)
[System.IO.File]::WriteAllText((Join-Path $downloadsDir "QuarterlyReport_Copy(1).txt"), $duplicatePayload)

$uniquePayload = "SimpleDisk unique file content " * 4096
[System.IO.File]::WriteAllText((Join-Path $docsDir "ArchitectureNotes.md"), $uniquePayload)

# 2. Junk & Temp files
$tempCacheDir = Join-Path $TargetRoot "AppData\Local\Temp"
$browserCacheDir = Join-Path $TargetRoot "AppData\Local\Google\Chrome\User Data\Default\Cache"
New-Item -ItemType Directory -Path $tempCacheDir -Force | Out-Null
New-Item -ItemType Directory -Path $browserCacheDir -Force | Out-Null

$oldDate = (Get-Date).AddDays(-15)
$tempFile1 = Join-Path $tempCacheDir "stale_build_01.tmp"
[System.IO.File]::WriteAllText($tempFile1, ("TEMP_DATA_" * 2048))
(Get-Item $tempFile1).LastWriteTime = $oldDate

$cacheFile1 = Join-Path $browserCacheDir "f_0001a2"
[System.IO.File]::WriteAllText($cacheFile1, ("CHROME_CACHE_" * 4096))
(Get-Item $cacheFile1).LastWriteTime = $oldDate

$partialDownload = Join-Path $downloadsDir "ubuntu-desktop.iso.crdownload"
[System.IO.File]::WriteAllText($partialDownload, ("PARTIAL_DOWNLOAD_" * 4096))
(Get-Item $partialDownload).LastWriteTime = $oldDate

# 3. Large sparse file (~550 MB logical size)
$largeMediaDir = Join-Path $TargetRoot "Videos\Captures"
New-Item -ItemType Directory -Path $largeMediaDir -Force | Out-Null
$largeFilePath = Join-Path $largeMediaDir "RawGameplayRecording_4K.mp4"
$fs = [System.IO.File]::Open($largeFilePath, [System.IO.FileMode]::Create, [System.IO.FileAccess]::Write)
try {
    $fs.SetLength(550MB)
}
finally {
    $fs.Dispose()
}

# 4. Empty folders
New-Item -ItemType Directory -Path (Join-Path $TargetRoot "EmptyFolder_A\NestedEmpty") -Force | Out-Null
New-Item -ItemType Directory -Path (Join-Path $TargetRoot "EmptyFolder_B") -Force | Out-Null

# 5. Deep folder path
$deepPath = $TargetRoot
for ($i = 1; $i -le 12; $i++) {
    $deepPath = Join-Path $deepPath ("Level_{0:D2}" -f $i)
}
New-Item -ItemType Directory -Path $deepPath -Force | Out-Null
[System.IO.File]::WriteAllText((Join-Path $deepPath "deep_leaf.log"), "Deep leaf log entry")

Write-Host "Sandbox created successfully at: $TargetRoot" -ForegroundColor Green

