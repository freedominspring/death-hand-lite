#Requires -Version 7.4
param([Parameter(Mandatory)][string]$Engine,[string]$AndroidJar)
$ErrorActionPreference='Stop'
if (!$env:DHLITE_MOBILE_DATA -or !$env:TEMP) { throw 'Set DHLITE_MOBILE_DATA and an isolated TEMP first.' }
$enginePath = (Resolve-Path -LiteralPath $Engine).Path
$root = Join-Path $env:TEMP ('lite-rust-profile-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $root
[IO.File]::WriteAllText("$root/DISPOSABLE",'Lite.Profile.Test.1')
$old = $env:DHLITE_PROFILE_FIXTURE
$oldIn=$env:DHLITE_JAVA_PROBE
$oldOut=$env:DHLITE_PORTABLE_PROBE
$oldInput=$env:DHLITE_INPUT_PROBE
$probe = Join-Path $root 'TestProfile.exe'
$levels = Join-Path $env:DHLITE_MOBILE_DATA 'levels.txt'
$probeSource = Join-Path $PSScriptRoot 'tests\ProfileProbe.cs'
& "$env:SystemRoot/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /platform:x64 "/out:$probe" $probeSource
if ($LASTEXITCODE) {throw 'Cannot compile .NET Framework test reader'}
try {
    $env:DHLITE_PROFILE_FIXTURE=$root
    & $probe create $enginePath $root $levels
    if ($LASTEXITCODE) {throw 'Windows fixture creation failed'}
    $env:DHLITE_PORTABLE_PROBE=$root
    $env:DHLITE_INPUT_PROBE=if($AndroidJar){$root}else{$null}
    & cargo test --manifest-path (Join-Path $PSScriptRoot Cargo.toml) --locked --offline --features unified --bin death-hand-lite-shell -- phone_pc_phone physical_bindings_follow rust_match_after_phone_import --test-threads=1
    if ($LASTEXITCODE) {throw 'Portable fixture creation failed'}
    $android=Join-Path $PSScriptRoot '../Android'
    if($AndroidJar) {
        $api=(Resolve-Path -LiteralPath $AndroidJar).Path
        $inputClasses=@('KeyboardLayout','PadLayout','ClassDraft','SpeakerMix','TouchSprint','MapPress','WeaponWheel') |
            ForEach-Object {"$android/src/com/melodiumhouse/deathhandlite/$_.java"}
        & javac -encoding UTF-8 -classpath $api -d $root @inputClasses "$android/tests/LookParityTest.java"
        if ($LASTEXITCODE) {throw 'Input classes failed to compile'}
        & java -cp "$root;$api" com.melodiumhouse.deathhandlite.LookParityTest $root
        if ($LASTEXITCODE -or !(Test-Path -LiteralPath "$root/input-phone.txt")) {throw 'Android binding readback missing'}
    }
    & javac -encoding UTF-8 -d $root "$android/src/com/melodiumhouse/deathhandlite/PortableSave.java" "$android/tests/PortableSaveTest.java"
    if ($LASTEXITCODE) {throw 'Portable Java test compilation failed'}
    & java -cp $root com.melodiumhouse.deathhandlite.PortableSaveTest $root
    if ($LASTEXITCODE) {throw 'Android could not read or return the Windows transfer'}
    $env:DHLITE_PORTABLE_PROBE=$null
    $env:DHLITE_JAVA_PROBE=$root
    & cargo test --manifest-path (Join-Path $PSScriptRoot Cargo.toml) --locked --offline --features unified --bin death-hand-lite-shell -- --include-ignored --skip android_sqlite_round_trip --test-threads=1
    if ($LASTEXITCODE) {throw 'Rust import test failed'}
    & cargo test --manifest-path (Join-Path $PSScriptRoot Cargo.toml) --locked --offline --features unified --test windows_profile -- --ignored --test-threads=1
    if ($LASTEXITCODE) {throw 'Rust compatibility test failed'}
    $readback=Join-Path $root 'restart'
    $null=New-Item -ItemType Directory -Path $readback
    [IO.Directory]::Move("$root/next","$readback/profiles")
    & $probe check $enginePath $root $levels
    if ($LASTEXITCODE) {throw 'Windows reader mismatch'}
    # Use only fixture paths and the binary produced by this locked build.
    $exe=Join-Path $env:CARGO_TARGET_DIR 'debug/death-hand-lite-shell.exe'
    if (!(Test-Path -LiteralPath $exe)) {throw 'Standalone Rust executable missing'}
    function Run-CareerCommand([bool]$Success, [string[]]$Arguments) {
        $info=[Diagnostics.ProcessStartInfo]::new($exe)
        $info.UseShellExecute=$false
        $info.CreateNoWindow=$true
        $info.WindowStyle='Hidden'
        $info.WorkingDirectory=$root
        $info.RedirectStandardError=$true
        foreach($word in $Arguments){$info.ArgumentList.Add($word)}
        $p=[Diagnostics.Process]::Start($info)
        $diagnostic=$p.StandardError.ReadToEnd()
        $p.WaitForExit()
        if (($p.ExitCode -eq 0) -ne $Success) {throw "Unexpected exit $($p.ExitCode) from $($Arguments[0]): $diagnostic"}
        $p.Dispose()
    }
    $doc="$root/farm.dhlsave"
    $hash=(Get-FileHash -LiteralPath $doc).Hash
    $fresh="$root/CLI full"
    $archive="$root/CLI all profiles.dhlsave"
    $restore="$root/CLI restore"
    Run-CareerCommand $true @('--rust-import',$doc,$fresh)
    Run-CareerCommand $false @('--rust-import',$doc,$fresh)
    # Test a bare filename in the isolated working directory, then attempt
    # the same destination by absolute path to check non-replacement.
    Run-CareerCommand $true @('--rust-export',$fresh,[IO.Path]::GetFileName($archive))
    $exportHash=(Get-FileHash -LiteralPath $archive).Hash
    Run-CareerCommand $false @('--rust-export',$fresh,$archive)
    Run-CareerCommand $true @('--rust-restore',$archive,$restore)
    Run-CareerCommand $false @('--rust-restore',$archive,$restore)
    Run-CareerCommand $true @('--rust-import-profiles',$doc,"$root/CLI one",'rust_one')
    $one=Get-Content -Raw -LiteralPath "$root/CLI one/LiteRust-v1/base.dhlsave" | ConvertFrom-Json
    if ($one.Profiles.Count -ne 1 -or $one.Profiles[0].Id -ne 'rust_one' -or $one.World.totalMinedGold -ne '0') {throw 'Wrong selective transfer'}
    foreach($file in $doc,"$fresh/LiteRust-v1/base.dhlsave","$restore/LiteRust-v1/base.dhlsave"){
        if((Get-FileHash -LiteralPath $file).Hash -ne $hash){throw 'Legacy document changed'}
    }
    if((Get-FileHash -LiteralPath $archive).Hash -ne $exportHash){throw 'Existing Rust backup changed'}
    "Windows document unchanged $hash; Rust archive $exportHash; existing destinations refused"
    "Disposable C# -> Rust -> C# compatibility passed: $root"
} finally {
    $env:DHLITE_PROFILE_FIXTURE=$old
    $env:DHLITE_JAVA_PROBE=$oldIn
    $env:DHLITE_PORTABLE_PROBE=$oldOut
    $env:DHLITE_INPUT_PROBE=$oldInput
}
