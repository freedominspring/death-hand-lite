#Requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Stage,
    [Parameter(Mandatory=$true)][string]$SetupZip,
    [Parameter(Mandatory=$true)][hashtable]$RuntimeHashes,
    [Parameter(Mandatory=$true)]$SourceFiles,
    [string]$TestDirectory,
    [string]$VerifiedSetupFolder,
    [switch]$Unified
)
$ErrorActionPreference = 'Stop'
if (!$TestDirectory) { $TestDirectory = Join-Path ([IO.Path]::GetPathRoot($Stage)) ('lite-setup-check-' + [guid]::NewGuid().ToString('N').Substring(0,8)) }
$TestDirectory = [IO.Path]::GetFullPath($TestDirectory)
if (Test-Path -LiteralPath $TestDirectory) { throw 'Choose a new isolated installer test directory.' }
for ($Parent = [IO.Path]::GetDirectoryName($TestDirectory); $Parent; $Parent = [IO.Path]::GetDirectoryName($Parent)) {
    if ((Test-Path (Join-Path $Parent '.git')) -or (Test-Path (Join-Path $Parent 'install_manifest.json'))) {
        throw 'Installer test directory must be outside any source checkout or game installation.'
    }
}
New-Item -ItemType Directory -Path $TestDirectory | Out-Null
Write-Host "Isolated installer fixture: $TestDirectory"
$env:TEMP = $TestDirectory
$env:TMP = $TestDirectory
if (!$VerifiedSetupFolder) {
    $VerifiedSetupFolder = Join-Path $Stage 'extracted-setup'
    [IO.Compression.ZipFile]::ExtractToDirectory($SetupZip, $VerifiedSetupFolder)
}
$Setup = Join-Path $VerifiedSetupFolder 'DeathHandLite-Setup.exe'
$InstallRoot = Join-Path $TestDirectory "Test Install $([char]0x00e9)"
$SecondRoot = Join-Path $TestDirectory 'Test Separate Copy'
$ExtractedSources = Join-Path $TestDirectory 'test-source'
$UnusedSource = Join-Path $TestDirectory 'must-not-extract'

function Run-Setup([string]$Root, [string]$Options, [int]$ExpectedExit = 0) {
    $Invocation = Start-Process -FilePath $Setup -ArgumentList "--silent --no-shortcuts --install-dir `"$Root`" $Options" `
        -RedirectStandardOutput (Join-Path $Stage 'setup-test.stdout.txt') `
        -RedirectStandardError (Join-Path $Stage 'setup-test.stderr.txt') `
        -WindowStyle Hidden -PassThru -Wait
    if ($Invocation.ExitCode -ne $ExpectedExit) {
        throw "Setup returned $($Invocation.ExitCode), expected $ExpectedExit for $Options. See setup-test.stderr.txt."
    }
}
function Assert-Hash([string]$Path, [string]$Expected) {
    if ((Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash -ne $Expected) { throw "File differs: $Path" }
}

Write-Host 'Running extracted setup with source enabled...'
Run-Setup $InstallRoot "--action new-copy --include-source --source-dir `"$ExtractedSources`""
foreach ($File in $SourceFiles) { Assert-Hash (Join-Path $ExtractedSources $File.Path) $File.Sha256 }
foreach ($Path in $RuntimeHashes.Keys) { Assert-Hash (Join-Path $InstallRoot $Path) $RuntimeHashes[$Path] }
Assert-Hash (Join-Path $InstallRoot 'LICENSE.txt') (Get-FileHash -LiteralPath (Join-Path $PSScriptRoot '../LICENSE.txt')).Hash

Write-Host 'Testing gameplay on the installed executable and bundled assets...'
$Launcher = Join-Path $InstallRoot 'Client/DeathHandLite.exe'
$Engine = Join-Path $InstallRoot 'Client/DeathHandLiteEngine.exe'
if ($Unified) {
    $env:DHLITE_MOBILE_DATA = Join-Path $InstallRoot 'Client/GameData'
    if (Test-Path -LiteralPath $Engine) { throw 'Fresh standalone install contains the legacy game.' }
    $Gpu = & $Launcher --gpu-info | Out-String
    if ($LASTEXITCODE -ne 0 -or $Gpu -notmatch 'OpenGL vendor: \S' -or
        $Gpu -notmatch 'OpenGL renderer: \S' -or $Gpu -notmatch 'OpenGL version: \S') {
        throw "Installed OpenGL probe failed: $Gpu"
    }
    Write-Host $Gpu
    $Check = Join-Path $PSScriptRoot 'New-LiteDesktopShortcut.ps1'
    $Manifest = Join-Path $VerifiedSetupFolder 'release-manifest.json'
    $Release = [IO.File]::ReadAllText((Join-Path $VerifiedSetupFolder 'buildnumber.txt')).Trim()
    & $Check -Launcher $Launcher -ReleaseManifest $Manifest -ExpectedRelease $Release -VerifyOnly
    try {
        & $Check -Launcher $Launcher -ReleaseManifest $Manifest -ExpectedRelease ($Release+'-wrong') -VerifyOnly
        throw 'A mismatched build could become the desktop game.'
    } catch {
        if ($_.Exception.Message -ne 'Lite version mismatch. Desktop unchanged.') { throw }
    }
    foreach ($Case in 'Lobby','Bunker','Colditz') {
        & (Join-Path $PSScriptRoot '../RustShell/Test-UnifiedHost.ps1') -Executable $Launcher -Case $Case -Installed
    }
} else {
    & (Join-Path $PSScriptRoot 'Invoke-LiteSmoke.ps1') -Launcher $Launcher -Engine $Engine -Fixture (Join-Path $TestDirectory 'installed-game-smoke')
    & python -B (Join-Path $PSScriptRoot 'test_engine_exit.py') $Engine (Join-Path $TestDirectory 'installed-exit')
    if ($LASTEXITCODE) {throw 'Installed game failed its exit regression.'}
    & python -B (Join-Path $PSScriptRoot 'test_window_close.py') $Launcher $Engine (Join-Path $TestDirectory 'window-exit')
    if ($LASTEXITCODE) {throw 'Installed window close regression failed.'}
}

Write-Host 'Testing second copy, source-off default, repair, and uninstall...'
Run-Setup $SecondRoot "--action new-copy --source-dir `"$UnusedSource`""
if (Test-Path -LiteralPath $UnusedSource) { throw 'Setup extracted source despite the option being off.' }
Run-Setup $SecondRoot '--action new-copy' 1
$Sentinel = Join-Path $SecondRoot 'sample-save.json'
if ($Unified) {
    $Profiles = New-Item -ItemType Directory -Path (Join-Path $SecondRoot 'Client/RustProfiles')
    $Sentinel = Join-Path $Profiles.FullName 'sample-save.json'
}
[IO.File]::WriteAllText($Sentinel, '{"fixture":true}')
$SentinelHash = (Get-FileHash -LiteralPath $Sentinel).Hash
Run-Setup $SecondRoot '--action reinstall'
Assert-Hash $Sentinel $SentinelHash
$EditedReadme = Join-Path $SecondRoot 'README_FIRST.txt'
[IO.File]::AppendAllText($EditedReadme, "`r`nTest fixture: personal notes.`r`n")
$EditedHash = (Get-FileHash -LiteralPath $EditedReadme).Hash
Run-Setup $SecondRoot '--action reinstall' 1
Assert-Hash $EditedReadme $EditedHash
Run-Setup $SecondRoot '--action uninstall'
Assert-Hash $Sentinel $SentinelHash
Assert-Hash $EditedReadme $EditedHash
if (Test-Path -LiteralPath (Join-Path $SecondRoot 'Client/DeathHandLite.exe')) { throw 'Uninstall left the second game installed.' }
Assert-Hash $Launcher $RuntimeHashes['Client/DeathHandLite.exe']
if (!$Unified) { Assert-Hash $Engine $RuntimeHashes['Client/DeathHandLiteEngine.exe'] }
if (!(Test-Path -LiteralPath (Join-Path $ExtractedSources 'source-manifest.json'))) { throw 'Source export did not survive second-copy uninstall.' }

Write-Host 'Rebuilding from the extracted source and a new offline Cargo home...'
& (Join-Path $ExtractedSources 'Client/build_local.ps1')
& (Join-Path $ExtractedSources 'Client/DeathHandLiteTest.exe') --lite-selftest
if ($LASTEXITCODE) { throw 'Extracted-source engine rebuild tests failed.' }
$env:CARGO_HOME = Join-Path $TestDirectory 'verify-offline-cargo'
$env:CARGO_TARGET_DIR = Join-Path $TestDirectory 'verify-rust-build'
$env:CARGO_NET_OFFLINE = 'true'
& (Join-Path $ExtractedSources 'RustShell/Restore-CrateSources.ps1') -CargoHome $env:CARGO_HOME
$Features = @()
if ($Unified) { $Features = @('--features','unified') }
& cargo test --manifest-path (Join-Path $ExtractedSources 'RustShell/Cargo.toml') --locked --offline @Features -- --test-threads=1
if ($LASTEXITCODE) { throw 'Extracted Rust source failed to build and test offline.' }
if ($Unified) {
    $profileArgs = @{ Engine=(Join-Path $ExtractedSources 'Client/DeathHandLiteTest.exe') }
    foreach ($sdk in @($env:ANDROID_HOME,$env:ANDROID_SDK_ROOT)) {
        if (!$sdk) { continue }
        $jar = Join-Path $sdk 'platforms/android-36/android.jar'
        if (Test-Path -LiteralPath $jar -PathType Leaf) {
            $profileArgs.AndroidJar = $jar
            break
        }
    }
    if (!$profileArgs.ContainsKey('AndroidJar')) {
        Write-Warning 'Android input binding readback not run. Set ANDROID_HOME to the Android 36 SDK before release qualification.'
    }
    & (Join-Path $ExtractedSources 'RustShell/Test-ProfileRoundTrip.ps1') @profileArgs
    & cargo build --manifest-path (Join-Path $ExtractedSources 'RustShell/Cargo.toml') --locked --offline --release @Features
    if ($LASTEXITCODE) { throw 'Offline standalone release build failed.' }
    & (Join-Path $ExtractedSources 'RustShell/Test-UnifiedHost.ps1') -Executable (Join-Path $env:CARGO_TARGET_DIR 'release/death-hand-lite-shell.exe') -Case Lobby
}
Write-Host 'Installer integration and offline source rebuild passed.'
