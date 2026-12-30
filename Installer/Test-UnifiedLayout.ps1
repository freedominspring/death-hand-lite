#Requires -Version 7.4
# Narrow layout regression only. This diagnostic fixture is not a release
# and cannot replace the source/rebuild tests in Build-LiteRelease.
param(
    [Parameter(Mandatory)][string]$Data,
    [Parameter(Mandatory)][string]$AndroidApk,
    [Parameter(Mandatory)][string]$Executable,
    [Parameter(Mandatory)][string]$Scratch,
    [switch]$LayoutOnly
)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$base=(Get-Item -LiteralPath $Scratch).FullName
if (!(Test-Path -LiteralPath $base -PathType Container) -or
    [IO.DriveInfo]::new([IO.Path]::GetPathRoot($base)).AvailableFreeSpace -lt 3GB) {throw 'Need isolated scratch with room for test copies.'}
$stage=(New-Item -ItemType Directory -Path (Join-Path $base ('layout-'+[guid]::NewGuid().ToString('N').Substring(0,8)))).FullName
Write-Host "Diagnostic fixture only: $stage"
$previousTemp,$previousTmp,$oldAssets=$env:TEMP,$env:TMP,$env:DHLITE_MOBILE_DATA
try {
    $env:TEMP=$env:TMP=$stage
    $files=& (Join-Path $PSScriptRoot 'Get-UnifiedRuntime.ps1') -Stage $stage -Data $Data -AndroidApk $AndroidApk
    $files.Add('Client/DeathHandLite.exe',(Get-Item -LiteralPath $Executable).FullName)
    foreach ($file in 'Client/VERSION.txt','Client/assets/death_hand_lite.ico') { $files.Add($file,(Join-Path $root $file)) }
    $setup=Join-Path $stage 'LayoutCheck.exe'
    & "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize+ /platform:x64 /target:exe /define:LITE,UNIFIED "/out:$setup" /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll (Join-Path $PSScriptRoot 'DeathHandInstaller.cs') (Join-Path $PSScriptRoot 'SetupVersion.cs')
    if ($LASTEXITCODE) { throw 'Setup compilation failed' }
    $runtime=Join-Path $stage 'runtime.zip'
    $package=New-Item -ItemType Directory -Path (Join-Path $stage 'data')
    function Add-TestEntry($zip,$path,$name) {
        $null=[IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$path,$name,[IO.Compression.CompressionLevel]::NoCompression)
    }
    $zip=[IO.Compression.ZipFile]::Open($runtime,'Create')
    try {
        foreach ($key in $files.Keys) { Add-TestEntry $zip $files[$key] $key.Substring(7) }
    } finally { $zip.Dispose() }
    $version=[regex]::Match([IO.File]::ReadAllText($files['Client/VERSION.txt']),'(?m)^Version: ([0-9.]+)').Groups[1].Value
    $record=Join-Path $stage 'payload.json'
    @{Version=$version;ClientPackage='Client/runtime.zip';ClientSha256=(Get-FileHash -LiteralPath $runtime).Hash.ToLowerInvariant()} |
        ConvertTo-Json | Set-Content -LiteralPath $record -Encoding utf8NoBOM
    $zip=[IO.Compression.ZipFile]::Open((Join-Path $package.FullName 'lite-payload.zip'),'Create')
    try {
        Add-TestEntry $zip $record 'payload.json'
        Add-TestEntry $zip $runtime 'Client/runtime.zip'
        foreach ($file in 'README_FIRST.txt','LICENSE.txt','THIRD_PARTY_NOTICES.txt') { Add-TestEntry $zip (Join-Path $root $file) $file }
    } finally { $zip.Dispose() }
    $install=Join-Path $stage "Test Install $([char]0xe9)"
    function Invoke-Fixture([string]$action) {
        & $setup --silent --no-shortcuts --install-dir $install --action $action
        if ($LASTEXITCODE) { throw "Setup $action failed." }
    }
    Invoke-Fixture new-copy
    $launcher=Join-Path $install 'Client/DeathHandLite.exe'
    # Produce expectations only from the staging inputs. Exercise the same
    # version, member and hash checks as a desktop switch, without changing it.
    $release=(Get-Content -LiteralPath $files['Client/VERSION.txt'] | Where-Object { $_ -like 'Release: *' }) -replace '^Release: ',''
    $receipt=Join-Path $stage 'fixture-runtime.json'
    $members=foreach ($key in $files.Keys) {
        if ($key -eq 'Client/DeathHandLite.exe') { continue }
        [ordered]@{Path=$key;Length=(Get-Item -LiteralPath $files[$key]).Length;Sha256=(Get-FileHash -LiteralPath $files[$key]).Hash}
    }
    [ordered]@{UnifiedRust=$true;Release=$release;ExecutableSha256=(Get-FileHash -LiteralPath $Executable).Hash;RuntimeFiles=$members} |
        ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $receipt -Encoding utf8NoBOM
    $checkDesktop=Join-Path $PSScriptRoot 'New-LiteDesktopShortcut.ps1'
    & $checkDesktop -Launcher $launcher -ExpectedRelease $release -ReleaseManifest $receipt -VerifyOnly
    # A changed executable must not be eligible for the desktop shortcut.
    # Corrupt only the expected hash, never the installed file.
    $badReceipt=Join-Path $stage 'fixture-mismatch.json'
    $mismatch=Get-Content -Raw -LiteralPath $receipt | ConvertFrom-Json
    $mismatch.ExecutableSha256='0'*64
    $mismatch | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $badReceipt -Encoding utf8NoBOM
    $blocked=$false
    try {
        & $checkDesktop -Launcher $launcher -ExpectedRelease $release -ReleaseManifest $badReceipt -VerifyOnly
    } catch {
        if ($_.Exception.Message -ne 'Lite launcher mismatch. Desktop unchanged.') {throw}
        $blocked=$true
    }
    if (!$blocked) {throw 'Desktop verification allowed a different executable.'}
    Write-Host 'Rejected mismatched launcher receipt; desktop unchanged.'
    if (!$LayoutOnly) {
        $env:DHLITE_MOBILE_DATA=Join-Path $install 'Client/GameData'
        foreach ($case in 'Lobby','Bunker','Colditz') {
            & (Join-Path $root 'RustShell/Test-UnifiedHost.ps1') -Executable $launcher -Case $case -Installed
        }
    }
    $profiles=New-Item -ItemType Directory -Path (Join-Path $install 'Client/RustProfiles')
    $sentinel=Join-Path $profiles.FullName 'offline-fixture.txt'
    [IO.File]::WriteAllText($sentinel,'Disposable test career')
    $hash=(Get-FileHash -LiteralPath $sentinel).Hash
    foreach ($action in 'reinstall','uninstall') {
        Invoke-Fixture $action
        if ((Get-FileHash -LiteralPath $sentinel).Hash -ne $hash) {throw "Save modified by $action"}
        if ((Test-Path -LiteralPath $launcher) -ne ($action -eq 'reinstall')) {throw "Unexpected launcher after $action"}
        if ($action -eq 'reinstall') {
            & $checkDesktop -Launcher $launcher -ExpectedRelease $release -ReleaseManifest $receipt -VerifyOnly
        }
    }
    if ($LayoutOnly) {
        'PASS: layout only. Install, shortcut checks, repair and uninstall preserved the fixture. No GL run.'
    } else {
        'PASS: standalone install, hosted OpenGL, repair and uninstall with career preservation.'
    }
} finally {
    $env:TEMP,$env:TMP,$env:DHLITE_MOBILE_DATA=$previousTemp,$previousTmp,$oldAssets
}
