param(
    [Parameter(Mandatory = $true)][string]$StageDirectory
)

$ErrorActionPreference = 'Stop'
$source = Split-Path -Parent $PSScriptRoot
if (Test-Path -LiteralPath $StageDirectory) {
    throw 'Use a new staging directory to prevent overwriting existing test data.'
}
$stage = (New-Item -Path $StageDirectory -ItemType Directory).FullName
$fixtures = Join-Path $stage 'fixtures'
New-Item -Path (Join-Path $stage 'assets') -ItemType Directory | Out-Null
Copy-Item -LiteralPath (Join-Path $source 'Client/content') -Destination $stage -Recurse
$envKeys = @('TEMP', 'TMP', 'CARGO_TARGET_DIR', 'DHLITE_WINDOWS_REFERENCE_DIR')
$previous = @{}
foreach ($key in $envKeys) { $previous[$key] = [Environment]::GetEnvironmentVariable($key, 'Process') }
try {
    $env:TEMP = $env:TMP = $stage
    $env:CARGO_TARGET_DIR = Join-Path $stage 'target'
    $env:DHLITE_WINDOWS_REFERENCE_DIR = $fixtures
    & (Join-Path $source 'Client/build_local.ps1') -TestOutputDirectory $stage
    $engine = Join-Path $stage 'DeathHandLiteTest.exe'
    & $engine --lite-export-surfaces $fixtures
    if ($LASTEXITCODE -ne 0) { throw 'Windows surface export failed.' }
    & $engine --lite-export-wall-reference $fixtures
    if ($LASTEXITCODE -ne 0) { throw 'Windows wall-query export failed.' }
    Get-FileHash -LiteralPath (Join-Path $fixtures 'bunker.dhs'), (Join-Path $fixtures 'colditz.dhs')
    $manifest = Join-Path $PSScriptRoot 'Cargo.toml'
    cargo test --manifest-path $manifest --locked --offline --lib
    if ($LASTEXITCODE -ne 0) { throw 'Portable unit tests failed.' }
    cargo test --manifest-path $manifest --locked --offline --test windows_geometry -- --ignored --nocapture
    if ($LASTEXITCODE -ne 0) { throw 'Windows/Rust geometry parity test failed.' }
} finally {
    foreach ($key in $envKeys) { [Environment]::SetEnvironmentVariable($key, $previous[$key], 'Process') }
}
