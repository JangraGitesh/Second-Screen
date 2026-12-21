<#
.SYNOPSIS
    Reconstructed master build script for the Second Screen project.

.DESCRIPTION
    Original build scripts were not present on disk. Builds:
      - Windows launcher:   app\src\SecondScreen.cs -> build\SecondScreen.exe
      - Windows installers: installer\src\SecondScreen_Setup.cs & SecondScreen_Windows_Setup.cs
                            (requires external binaries + APK via -ExternalDir or -PayloadZip)
      - Android APK:        android\build_apk.ps1 -> build\SecondScreen_Android.apk
      - Legacy PhoneLink:   legacy\phonelink\src\PhoneLink.cs -> build\PhoneLink.exe
                            (and PhoneLink_Setup.exe if -PhoneLinkPayloadZip is supplied)
      - KSU/Magisk module:  module\ -> build\ksu_wireless_adb_5555.zip
#>

[CmdletBinding()]
param(
    [string]$OutDir = (Join-Path $PSScriptRoot 'build'),
    [string]$ExternalDir = '',
    [string]$PayloadZip = '',
    [string]$PhoneLinkPayloadZip = '',
    [switch]$SkipAndroid,
    [switch]$SkipModule,
    [switch]$SkipLegacy,
    [switch]$LauncherOnly
)

$ErrorActionPreference = 'Stop'

function Find-CscExe {
    foreach ($p in @(
        (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'),
        (Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe')
    )) {
        if (Test-Path -LiteralPath $p) { return $p }
    }
    throw '.NET Framework 4.0 csc.exe was not found.'
}

function Invoke-Csc([string]$CscPath, [string[]]$CompilerArgs) {
    & $CscPath @CompilerArgs
    if ($LASTEXITCODE -ne 0) {
        throw "csc.exe failed with exit code $LASTEXITCODE"
    }
}

$csc = Find-CscExe
New-Item -ItemType Directory -Path $OutDir -Force | Out-Null

# 1. SecondScreen.exe
$icoPath = Join-Path $PSScriptRoot 'app\data\SecondScreen.ico'
$pngPath = Join-Path $PSScriptRoot 'installer\data\SecondScreen.icon.png'
$launcherExe = Join-Path $OutDir 'SecondScreen.exe'
Write-Host '[1/5] Compiling SecondScreen.exe...'
Invoke-Csc $csc @(
    '/nologo', '/target:winexe', '/platform:anycpu', '/optimize+',
    "/win32icon:$icoPath",
    '/reference:System.dll', '/reference:System.Drawing.dll', '/reference:System.Windows.Forms.dll',
    "/out:$launcherExe",
    (Join-Path $PSScriptRoot 'app\src\SecondScreen.cs')
)

# 2. Android APK
$builtApk = Join-Path $OutDir 'SecondScreen_Android.apk'
if (-not $SkipAndroid -and -not $LauncherOnly) {
    Write-Host '[2/5] Building SecondScreen_Android.apk...'
    & (Join-Path $PSScriptRoot 'android\build_apk.ps1') -OutApk $builtApk
    if ($LASTEXITCODE -ne 0) { throw "android\build_apk.ps1 failed ($LASTEXITCODE)" }
}

# 3. KSU / Magisk module zip
if (-not $SkipModule -and -not $LauncherOnly) {
    Write-Host '[3/5] Packaging ksu_wireless_adb_5555.zip...'
    $modZip = Join-Path $OutDir 'ksu_wireless_adb_5555.zip'
    if (Test-Path -LiteralPath $modZip) { Remove-Item -LiteralPath $modZip -Force }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::CreateFromDirectory((Join-Path $PSScriptRoot 'module'), $modZip, [System.IO.Compression.CompressionLevel]::Optimal, $false)
}

# 4. Windows installers
if (-not $LauncherOnly -and (-not [string]::IsNullOrEmpty($PayloadZip) -or -not [string]::IsNullOrEmpty($ExternalDir))) {
    Write-Host '[4/5] Compiling SecondScreen installers...'
    $builtPayload = Join-Path $OutDir 'SecondScreen.payload.zip'
    if (-not [string]::IsNullOrEmpty($PayloadZip)) {
        Copy-Item -LiteralPath $PayloadZip -Destination $builtPayload -Force
    } else {
        $stageDir = Join-Path $OutDir 'payload_stage'
        if (Test-Path -LiteralPath $stageDir) { Remove-Item -LiteralPath $stageDir -Recurse -Force }
        New-Item -ItemType Directory -Path $stageDir -Force | Out-Null
        Copy-Item -LiteralPath $launcherExe -Destination (Join-Path $stageDir 'SecondScreen.exe') -Force
        Copy-Item -LiteralPath $icoPath -Destination (Join-Path $stageDir 'SecondScreen.ico') -Force
        foreach ($py in @('second_display.py', 'vdd_control.py', 'mirror_phone.py')) {
            Copy-Item -LiteralPath (Join-Path $PSScriptRoot "app\src\$py") -Destination (Join-Path $stageDir $py) -Force
        }
        if (Test-Path -LiteralPath $builtApk) {
            Copy-Item -LiteralPath $builtApk -Destination (Join-Path $stageDir 'SecondScreen_Android.apk') -Force
        }
        foreach ($rel in @('adb.exe', 'AdbWinApi.dll', 'AdbWinUsbApi.dll', 'driver\parsec-vdd-0.45.0.0.exe')) {
            $src = Join-Path $ExternalDir $rel
            if (-not (Test-Path -LiteralPath $src)) { throw "Missing external file: $src" }
            $dst = Join-Path $stageDir $rel
            New-Item -ItemType Directory -Path (Split-Path -Parent $dst) -Force | Out-Null
            Copy-Item -LiteralPath $src -Destination $dst -Force
        }
        if (Test-Path -LiteralPath $builtPayload) { Remove-Item -LiteralPath $builtPayload -Force }
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        [System.IO.Compression.ZipFile]::CreateFromDirectory($stageDir, $builtPayload, [System.IO.Compression.CompressionLevel]::Optimal, $false)
    }

    foreach ($pair in @(
        @('SecondScreen_Setup.cs', 'SecondScreen_Setup.exe'),
        @('SecondScreen_Windows_Setup.cs', 'SecondScreen_Windows_Setup.exe')
    )) {
        Invoke-Csc $csc @(
            '/nologo', '/target:winexe', '/platform:anycpu', '/optimize+',
            "/win32icon:$icoPath",
            "/resource:$builtPayload,SecondScreen.payload.zip",
            "/resource:$pngPath,SecondScreen.icon.png",
            '/reference:System.dll', '/reference:System.Drawing.dll', '/reference:System.Windows.Forms.dll',
            '/reference:System.IO.Compression.dll', '/reference:System.IO.Compression.FileSystem.dll',
            "/out:$(Join-Path $OutDir $pair[1])",
            (Join-Path $PSScriptRoot "installer\src\$($pair[0])")
        )
    }
}

# 5. Legacy PhoneLink launcher (and optional installer if -PhoneLinkPayloadZip provided)
if (-not $SkipLegacy -and -not $LauncherOnly) {
    Write-Host '[5/5] Compiling legacy PhoneLink.exe...'
    $plIco = Join-Path $PSScriptRoot 'legacy\phonelink\data\PhoneLink.ico'
    $plPng = Join-Path $PSScriptRoot 'legacy\phonelink\data\PhoneLink.icon.png'
    Invoke-Csc $csc @(
        '/nologo', '/target:winexe', '/platform:anycpu', '/optimize+',
        "/win32icon:$plIco",
        '/reference:System.dll', '/reference:System.Drawing.dll', '/reference:System.Windows.Forms.dll',
        "/out:$(Join-Path $OutDir 'PhoneLink.exe')",
        (Join-Path $PSScriptRoot 'legacy\phonelink\src\PhoneLink.cs')
    )
    if (-not [string]::IsNullOrEmpty($PhoneLinkPayloadZip)) {
        Invoke-Csc $csc @(
            '/nologo', '/target:winexe', '/platform:anycpu', '/optimize+',
            "/win32icon:$plIco",
            "/resource:$PhoneLinkPayloadZip,PhoneLink.payload.zip",
            "/resource:$plPng,PhoneLink.icon.png",
            '/reference:System.dll', '/reference:System.Drawing.dll', '/reference:System.Windows.Forms.dll',
            '/reference:System.IO.Compression.dll', '/reference:System.IO.Compression.FileSystem.dll',
            "/out:$(Join-Path $OutDir 'PhoneLink_Setup.exe')",
            (Join-Path $PSScriptRoot 'legacy\phonelink\src\PhoneLink_Setup.cs')
        )
    }
}

Write-Host "Build complete -> $OutDir"
