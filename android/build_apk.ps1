<#
.SYNOPSIS
    Reconstructed Android APK build script for Second Screen (com.gitesh.secondscreen).

.DESCRIPTION
    Original build script was not present on disk. Builds using Android SDK
    command-line build-tools (aapt2, d8, zipalign, apksigner) and JDK (javac,
    keytool) without Gradle, matching the structure of SecondScreen_Android.apk.
#>
[CmdletBinding()]
param(
    [string]$OutApk = (Join-Path $PSScriptRoot 'build\SecondScreen_Android.apk'),
    [string]$SdkRoot = (Join-Path $env:LOCALAPPDATA 'Android\Sdk'),
    [string]$BuildToolsVersion = '37.0.0',
    [string]$PlatformVersion = 'android-37.0',
    [string]$KeystorePath = '',
    [string]$KeystorePass = 'android',
    [string]$KeyAlias = 'androiddebugkey'
)

$ErrorActionPreference = 'Stop'

$bt = Join-Path $SdkRoot "build-tools\$BuildToolsVersion"
$androidJar = Join-Path $SdkRoot "platforms\$PlatformVersion\android.jar"
$aapt2 = Join-Path $bt 'aapt2.exe'
$d8 = Join-Path $bt 'd8.bat'
$zipalign = Join-Path $bt 'zipalign.exe'
$apksigner = Join-Path $bt 'apksigner.bat'

foreach ($req in @($androidJar, $aapt2, $d8, $zipalign, $apksigner)) {
    if (-not (Test-Path -LiteralPath $req)) {
        throw "Required Android SDK tool/jar not found: $req"
    }
}

$work = Join-Path (Split-Path -Parent $OutApk) 'apk_work'
if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
$resZip = Join-Path $work 'res.zip'
$genDir = Join-Path $work 'gen'
$clsDir = Join-Path $work 'classes'
$dexDir = Join-Path $work 'dex'
$unsignedApk = Join-Path $work 'unsigned.apk'
$alignedApk = Join-Path $work 'aligned.apk'
New-Item -ItemType Directory -Path $genDir, $clsDir, $dexDir -Force | Out-Null
New-Item -ItemType Directory -Path (Split-Path -Parent $OutApk) -Force | Out-Null

Write-Host '[1/5] Compiling resources with aapt2...'
& $aapt2 compile --dir (Join-Path $PSScriptRoot 'res') -o $resZip
if ($LASTEXITCODE -ne 0) { throw "aapt2 compile failed ($LASTEXITCODE)" }

Write-Host '[2/5] Linking APK and generating R.java...'
& $aapt2 link -o $unsignedApk -I $androidJar --manifest (Join-Path $PSScriptRoot 'AndroidManifest.xml') --java $genDir --auto-add-overlay $resZip
if ($LASTEXITCODE -ne 0) { throw "aapt2 link failed ($LASTEXITCODE)" }

Write-Host '[3/5] Compiling Java sources with javac...'
$lambdaStubs = Join-Path $bt 'core-lambda-stubs.jar'
$bootCp = if (Test-Path -LiteralPath $lambdaStubs) { "$androidJar;$lambdaStubs" } else { $androidJar }
$javaFiles = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src'), $genDir -Recurse -Filter '*.java' | ForEach-Object { $_.FullName })
& javac -source 1.8 -target 1.8 -bootclasspath $bootCp -d $clsDir @javaFiles
if ($LASTEXITCODE -ne 0) { throw "javac failed ($LASTEXITCODE)" }

Write-Host '[4/5] Converting bytecode to DEX with d8...'
$classFiles = @(Get-ChildItem -LiteralPath $clsDir -Recurse -Filter '*.class' | ForEach-Object { $_.FullName })
& $d8 --lib $androidJar --min-api 29 --output $dexDir @classFiles
if ($LASTEXITCODE -ne 0) { throw "d8 failed ($LASTEXITCODE)" }

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [System.IO.Compression.ZipFile]::Open($unsignedApk, [System.IO.Compression.ZipArchiveMode]::Update)
try {
    [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, (Join-Path $dexDir 'classes.dex'), 'classes.dex', [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
} finally {
    $zip.Dispose()
}

Write-Host '[5/5] Aligning and signing APK...'
& $zipalign -f 4 $unsignedApk $alignedApk
if ($LASTEXITCODE -ne 0) { throw "zipalign failed ($LASTEXITCODE)" }

if ([string]::IsNullOrEmpty($KeystorePath)) {
    $KeystorePath = Join-Path $work 'debug.keystore'
    $keytoolCmd = Get-Command keytool -ErrorAction SilentlyContinue
    $keytool = if ($keytoolCmd) { $keytoolCmd.Source } else {
        $jdkKeytool = Get-ChildItem -LiteralPath 'C:\Program Files\Java' -Recurse -Filter 'keytool.exe' -ErrorAction SilentlyContinue | Where-Object { $_.FullName -like '*jdk*' } | Select-Object -First 1
        if ($jdkKeytool) { $jdkKeytool.FullName } else { throw 'keytool.exe was not found.' }
    }
    & $keytool -genkeypair -noprompt -keystore $KeystorePath -storepass $KeystorePass -alias $KeyAlias -keypass $KeystorePass -keyalg RSA -keysize 2048 -validity 10000 -dname 'CN=Second Screen Debug,O=Gitesh,C=IN' | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "keytool failed ($LASTEXITCODE)" }
}

& $apksigner sign --ks $KeystorePath --ks-pass "pass:$KeystorePass" --ks-key-alias $KeyAlias --key-pass "pass:$KeystorePass" --out $OutApk $alignedApk
if ($LASTEXITCODE -ne 0) { throw "apksigner failed ($LASTEXITCODE)" }

Write-Host "APK built: $OutApk"
