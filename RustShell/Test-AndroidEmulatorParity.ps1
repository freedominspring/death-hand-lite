param(
    [Parameter(Mandatory = $true)][string]$SdkRoot,
    [Parameter(Mandatory = $true)][string]$JdkRoot,
    [Parameter(Mandatory = $true)][string]$NativeTestsDirectory,
    [Parameter(Mandatory = $true)][string]$WindowsFixturesDirectory,
    [Parameter(Mandatory = $true)][string]$StageDirectory,
    [string]$EmulatorPath
)

$ErrorActionPreference = 'Stop'
$sdk = (Resolve-Path -LiteralPath $SdkRoot).ProviderPath
$jdk = (Resolve-Path -LiteralPath $JdkRoot).ProviderPath
$tests = (Resolve-Path -LiteralPath $NativeTestsDirectory).ProviderPath
$fixtures = (Resolve-Path -LiteralPath $WindowsFixturesDirectory).ProviderPath
if (!$EmulatorPath) { $EmulatorPath = Join-Path $sdk 'emulator/emulator.exe' }
$emu = (Resolve-Path -LiteralPath $EmulatorPath).ProviderPath
$adb = Join-Path $sdk 'platform-tools/adb.exe'
$manager = Join-Path $sdk 'cmdline-tools/latest/bin/avdmanager.bat'
$serial = 'emulator-5572'
$guestDir = '/data/local/tmp/dhlite-parity'
if (((& $adb devices) -match "^$serial\s") -or
    (Get-NetTCPConnection -LocalPort 5572,5573 -State Listen -ErrorAction SilentlyContinue)) {
    throw 'Requested emulator ports are in use; existing devices are not touched.'
}
if (Test-Path -LiteralPath $StageDirectory) {
    throw 'Use a new staging directory to prevent overwriting existing test data.'
}
$stage = (New-Item -Path $StageDirectory -ItemType Directory).FullName
$envKeys = @('TEMP', 'TMP', 'JAVA_HOME', 'ANDROID_HOME', 'ANDROID_SDK_ROOT', 'ANDROID_USER_HOME', 'ANDROID_AVD_HOME')
$previous = @{}
foreach ($key in $envKeys) { $previous[$key] = [Environment]::GetEnvironmentVariable($key, 'Process') }
$guest = $null
try {
    $env:TEMP = $env:TMP = $stage
    $env:JAVA_HOME = $jdk
    $env:ANDROID_HOME = $env:ANDROID_SDK_ROOT = $sdk
    $env:ANDROID_USER_HOME = $stage
    $env:ANDROID_AVD_HOME = (New-Item -Path (Join-Path $stage 'avd') -ItemType Directory).FullName
    'no' | & $manager create avd --name DeathHandLiteParity --package 'system-images;android-31;default;x86_64' --device pixel_4
    if ($LASTEXITCODE -ne 0) { throw 'AVD creation failed.' }
    $emuOptions = @{
        FilePath = $emu
        ArgumentList = @('-avd', 'DeathHandLiteParity', '-port', '5572', '-no-window', '-no-snapshot',
            '-no-audio', '-no-boot-anim', '-gpu', 'swiftshader', '-partition-size', '512')
        WindowStyle = 'Hidden'
        PassThru = $true
        RedirectStandardOutput = Join-Path $stage 'emulator.out'
        RedirectStandardError = Join-Path $stage 'emulator.err'
    }
    $guest = Start-Process @emuOptions
    $deadline = (Get-Date).AddSeconds(150)
    do {
        if ($guest.HasExited) { throw "Emulator exited (see $stage)." }
        $boot = & $adb -s $serial shell getprop sys.boot_completed 2>$null
        if ($LASTEXITCODE -eq 0 -and $boot -eq '1') { break }
        Start-Sleep -Seconds 2
    } while ((Get-Date) -lt $deadline)
    if ($boot -ne '1') { throw "Emulator failed to boot (see $stage)." }
    & $adb -s $serial shell getprop ro.build.version.sdk
    & $adb -s $serial shell mkdir $guestDir
    if ($LASTEXITCODE -ne 0) { throw 'Could not create the fixture directory in Android.' }
    foreach ($item in @('bunker.dhs', 'colditz.dhs', 'bunker.walls', 'colditz.walls')) {
        & $adb -s $serial push (Join-Path $fixtures $item) "$guestDir/$item"
        if ($LASTEXITCODE -ne 0) { throw "Could not stage $item." }
    }
    foreach ($item in @('portable-tests', 'geometry-parity')) {
        & $adb -s $serial push (Join-Path $tests "x86_64-linux-android-$item") "$guestDir/$item"
        if ($LASTEXITCODE -ne 0) { throw "Could not stage $item." }
        & $adb -s $serial shell chmod 700 "$guestDir/$item"
        if ($LASTEXITCODE -ne 0) { throw "Could not mark $item executable." }
    }
    & $adb -s $serial shell "$guestDir/portable-tests"
    if ($LASTEXITCODE -ne 0) { throw 'Android native unit tests failed.' }
    & $adb -s $serial shell "DHLITE_WINDOWS_REFERENCE_DIR=$guestDir $guestDir/geometry-parity --ignored --nocapture"
    if ($LASTEXITCODE -ne 0) { throw 'Android native geometry parity failed.' }
} finally {
    if ($null -ne $guest -and !$guest.HasExited) {
        & $adb -s $serial emu kill 2>$null | Out-Null
        if (!$guest.WaitForExit(10000)) { $guest.Kill(); $guest.WaitForExit() }
    }
    foreach ($key in $envKeys) { [Environment]::SetEnvironmentVariable($key, $previous[$key], 'Process') }
}
