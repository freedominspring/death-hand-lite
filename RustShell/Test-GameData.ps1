#Requires -Version 7.4
# Compare the Windows data tree to the paired APK build's asset receipt.
param(
    [Parameter(Mandatory)][string]$Data,
    [Parameter(Mandatory)][string]$AndroidManifest
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $Data).ProviderPath
$manifest = Get-Content -LiteralPath $AndroidManifest -Raw | ConvertFrom-Json
$version = [IO.File]::ReadAllText((Join-Path $root 'buildnumber.txt')).Trim()
if ($manifest.id -cne 'com.melodiumhouse.deathhandlite' -or
    $manifest.version -cnotmatch '^([0-9.]+)-dev[0-9]+\+([0-9]{8}T[0-9]{6}Z)$' -or
    "$($Matches[1])+$($Matches[2])" -cne $version) {
    throw "Not the paired Android build for $version"
}
$expected = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
foreach ($item in $manifest.files) {
    if ($item.path.StartsWith('assets/', [StringComparison]::Ordinal)) {
        $expected.Add($item.path.Substring(7), $item)
    }
}
if (!$expected.ContainsKey('buildnumber.txt') -or !$expected.ContainsKey('levels.txt') -or
    !$expected.ContainsKey('armory.tsv')) { throw 'Incomplete Android asset receipt.' }
$count = 0
$bytes = 0L
$scenes = 0
foreach ($file in Get-ChildItem -LiteralPath $root -Recurse -Force -File) {
    $name = [IO.Path]::GetRelativePath($root, $file.FullName).Replace('\','/')
    if (!$expected.ContainsKey($name)) { throw "Unexpected Windows asset: $name" }
    $reference = $expected[$name]
    [void]$expected.Remove($name)
    if ($name -ceq 'buildnumber.txt') { continue }
    if ($file.Length -ne $reference.bytes -or
        (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash -ne $reference.sha256) {
        throw "Different Windows asset: $name"
    }
    if ($name.EndsWith('/scene.dhs')) { $scenes++ }
    $bytes += $file.Length
    $count++
}
if ($expected.Count) { throw "Missing Windows assets: $($expected.Keys -join ', ')" }
if ($scenes -ne 9) { throw "Expected nine scenes, found $scenes" }
[ordered]@{
    windows = $version
    android = $manifest.version
    apk_sha256 = $manifest.apk_sha256
    manifest_sha256 = (Get-FileHash -LiteralPath $AndroidManifest -Algorithm SHA256).Hash
    identical_files = $count
    identical_bytes = $bytes
    scenes = $scenes
    version_labels = 'platform specific'
} | ConvertTo-Json
