#Requires -Version 7.4
# Compare the tagged Android simulation and current fixed-step core. No checkout or production saves.
param(
    [Parameter(Mandatory)][string]$OldData,
    [Parameter(Mandatory)][string]$Data,
    [Parameter(Mandatory)][string]$Scratch
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$repo = Split-Path -Parent $PSScriptRoot
$commit = 'efd6a7e37683498afb9a42edaf76c3c7206a3916'
if ((git -C $repo rev-parse 'death-hand-lite-pre-rust-0.1.32^{commit}') -cne $commit) {
    throw 'Unexpected rollback revision'
}
if ((Get-Content -Raw -LiteralPath "$OldData/buildnumber.txt").Trim() -cne '0.1.32-dev72+20261217T220923Z') {
    throw 'Use the dev72 APK assets as the reference'
}
$stage = (New-Item -ItemType Directory -Path (Join-Path $Scratch "replay-$(New-Guid)")).FullName
$prior = $env:TEMP
$priorTmp = $env:TMP
try {
    $env:TEMP = $env:TMP = $stage
    Write-Output "Replaying $commit against $(git -C $repo rev-parse HEAD); stage=$stage"
    git -C $repo archive --format=zip "--output=$stage/original.zip" $commit -- RustShell/src
    [IO.Compression.ZipFile]::ExtractToDirectory("$stage/original.zip", "$stage/old")
    $compile = @('--edition=2024','-C','debuginfo=0','-C','codegen-units=1')
    rustc @compile --crate-type rlib --crate-name legacy "$stage/old/RustShell/src/lib.rs" -o "$stage/liblegacy.rlib"
    rustc @compile --crate-type rlib --crate-name current "$PSScriptRoot/src/lib.rs" -o "$stage/libcurrent.rlib"
    rustc @compile --extern "legacy=$stage/liblegacy.rlib" --extern "current=$stage/libcurrent.rlib" -C link-arg=/DEBUG:NONE "$PSScriptRoot/probes/preconversion.rs" -o "$stage/compare.exe"
    & "$stage/compare.exe" $OldData $Data
} finally {
    $env:TEMP = $prior
    $env:TMP = $priorTmp
}
