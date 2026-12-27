<#
.SYNOPSIS
    Installs Gemini Desktop Pet into Antigravity's global plugins directory
    (~/.gemini/config/plugins/gemini-desktop-pet).
#>
$ErrorActionPreference = 'Stop'

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$TargetDir = Join-Path $env:USERPROFILE '.gemini\config\plugins\gemini-desktop-pet'

$ExePath = Join-Path $Root 'sidecars\gemini-pet\GeminiPet.exe'
if (-not (Test-Path $ExePath)) {
    Write-Host '[Install] GeminiPet.exe not found, building first...' -ForegroundColor Yellow
    & (Join-Path $Root 'build.ps1')
}

# Stop running GeminiPet.exe if updating an existing installation
Get-Process -Name 'GeminiPet' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 300

if (Test-Path $TargetDir) {
    Remove-Item -Path $TargetDir -Recurse -Force
}
New-Item -ItemType Directory -Path $TargetDir -Force | Out-Null

# Copy plugin runtime files only (skip raw_assets / dev scratch)
$ItemsToCopy = @('plugin.json', 'README.md', 'README.zh-CN.md', 'LICENSE', 'assets', 'skills', 'sidecars')
foreach ($item in $ItemsToCopy) {
    $src = Join-Path $Root $item
    if (Test-Path $src) {
        Copy-Item -Path $src -Destination (Join-Path $TargetDir $item) -Recurse -Force
    }
}

Write-Host "[Install] Installed plugin to: $TargetDir" -ForegroundColor Green
Write-Host '[Install] Open Antigravity -> Plugins -> Installed -> Gemini Desktop Pet to enable it!' -ForegroundColor Cyan
