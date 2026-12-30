#Requires -Version 7.4
# Same authored scenes, art, rules and audio on both platforms. The asset
# compiler runs in isolation and is never installed as part of the game.
param(
    [Parameter(Mandatory)][string]$StageDirectory,
    [ValidateSet('Windows','Android')][string]$Platform='Windows'
)

$ErrorActionPreference = 'Stop'
$source = Split-Path -Parent $PSScriptRoot
$folder = if ($Platform -eq 'Android') { 'apk-assets' } else { 'data' }
$tagFile = Join-Path $source $(if ($Platform -eq 'Android') { 'Android/buildnumber.txt' } else { 'Client/buildnumber.txt' })
$stage = [IO.Path]::GetFullPath($StageDirectory)
if ((Test-Path -LiteralPath (Join-Path $stage 'exporter')) -or
    (Test-Path -LiteralPath (Join-Path $stage $folder))) {
    throw 'Use a fresh stage; do not mix an older export with new data.'
}
$null = [IO.Directory]::CreateDirectory($stage)
$oldTemp, $oldTmp, $oldRoot = $env:TEMP, $env:TMP, $env:DHLITE_ANDROID_EXPORT_CONTENT_ROOT
try {
    $env:TEMP = $env:TMP = $stage
    $b = New-Item -Path (Join-Path $stage 'exporter') -ItemType Directory
    $assets = Join-Path $stage $folder
    Copy-Item -LiteralPath (Join-Path $source 'Client/content') -Destination $b.FullName -Recurse
    New-Item -ItemType Junction -Path (Join-Path $b.FullName 'assets') -Target (Join-Path $source 'Client/assets') | Out-Null
    & (Join-Path $source 'Client/build_local.ps1') -TestOutputDirectory $b.FullName
    $env:DHLITE_ANDROID_EXPORT_CONTENT_ROOT=Join-Path $source 'Client'
    & (Join-Path $b.FullName 'DeathHandLiteTest.exe') '--lite-export-android' $assets
    if ($LASTEXITCODE) { throw "Asset compiler exited $LASTEXITCODE" }
    if ((Get-Item -LiteralPath (Join-Path $assets 'input-prompts.bgra')).Length -ne (768 * 288 * 4)) {
        throw 'Missing or incomplete input prompt atlas.'
    }
    Copy-Item -LiteralPath $tagFile -Destination (Join-Path $assets 'buildnumber.txt')
    # The C# export prepares the reload layers in armory/ using the same masks as Windows.
    Copy-Item -LiteralPath (Join-Path $source 'Client/assets/impact_effect_sheet.png') -Destination (Join-Path $assets 'impacts.png')
    $sound = (New-Item -Path (Join-Path $assets 'sound') -ItemType Directory).FullName
    $soundRoot = (Get-Item -LiteralPath (Join-Path $source 'Client/assets/sounds')).FullName
    foreach ($clip in Get-ChildItem -LiteralPath $soundRoot -File -Recurse | Where-Object { $_.Extension -in '.mp3','.wav','.ogg' }) {
        $destination = Join-Path $sound $clip.FullName.Substring($soundRoot.Length + 1)
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination)) | Out-Null
        Copy-Item -LiteralPath $clip.FullName -Destination $destination
    }
    Copy-Item -LiteralPath (Join-Path $source 'LICENSE.txt') -Destination (Join-Path $assets 'LICENSE.txt')
    Copy-Item -LiteralPath (Join-Path $source 'PATCH_NOTES.md') -Destination (Join-Path $assets 'PATCH_NOTES.md')
    Copy-Item -LiteralPath (Join-Path $source 'THIRD_PARTY_NOTICES.txt') -Destination (Join-Path $assets 'THIRD_PARTY_NOTICES.txt')
    foreach ($map in 'bunker','colditz','dry_dock','lantern_row','alpine_switch','ochre_court','midway','painted_steps','brass_arcade') {
        foreach ($name in 'scene.dhs','rules.tsv','textureAtlas.png') {
            if ((Get-Item -LiteralPath (Join-Path $assets "$map/$name")).Length -le 0) {
                throw "Incomplete map $map/$name"
            }
        }
    }
} finally {
    $env:TEMP = $oldTemp
    $env:TMP = $oldTmp
    $env:DHLITE_ANDROID_EXPORT_CONTENT_ROOT = $oldRoot
}
