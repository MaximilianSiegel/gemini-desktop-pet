<#
.SYNOPSIS
    Zero-dependency build script for Gemini Desktop Pet (Windows .NET Framework 4.8 WPF).
.DESCRIPTION
    Compiles src/*.cs directly into sidecars/gemini-pet/GeminiPet.exe using the built-in
    Windows C# compiler (csc.exe) — no Visual Studio, Node.js, or Python required.
#>
$ErrorActionPreference = 'Stop'

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$Csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$WpfDir = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF'

if (-not (Test-Path $Csc)) {
    throw "C# compiler not found at $Csc. Please ensure .NET Framework 4.8 is installed."
}

$OutDir = Join-Path $Root 'sidecars\gemini-pet'
if (-not (Test-Path $OutDir)) {
    New-Item -ItemType Directory -Path $OutDir -Force | Out-Null
}
$OutExe = Join-Path $OutDir 'GeminiPet.exe'

$Sources = @(
    (Join-Path $Root 'src\Program.cs'),
    (Join-Path $Root 'src\PetI18n.cs'),
    (Join-Path $Root 'src\PetConfig.cs'),
    (Join-Path $Root 'src\WindowSurfaceTracker.cs'),
    (Join-Path $Root 'src\AntigravityClient.cs'),
    (Join-Path $Root 'src\ChatBubbleWindow.cs'),
    (Join-Path $Root 'src\PetWindow.cs')
)

Write-Host '[Build] Compiling GeminiPet.exe ...' -ForegroundColor Cyan

& $Csc `
    /nologo `
    /target:winexe `
    /optimize+ `
    /utf8output `
    "/out:$OutExe" `
    "/r:$WpfDir\PresentationCore.dll" `
    "/r:$WpfDir\PresentationFramework.dll" `
    "/r:$WpfDir\WindowsBase.dll" `
    /r:System.Xaml.dll `
    /r:System.Drawing.dll `
    /r:System.Windows.Forms.dll `
    /r:System.Web.Extensions.dll `
    $Sources

if ($LASTEXITCODE -ne 0) {
    throw "Build failed with exit code $LASTEXITCODE"
}

$LogoSrc = Join-Path $Root 'assets\logo.png'
if (Test-Path $LogoSrc) {
    Copy-Item -Path $LogoSrc -Destination (Join-Path $OutDir 'logo.png') -Force
}

Write-Host "[Build] Success! Output: $OutExe" -ForegroundColor Green
