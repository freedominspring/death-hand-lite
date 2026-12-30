#Requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$CargoHome,
    [Parameter(Mandatory=$true)][string]$Destination
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Locked-CrateSources.ps1')
$Packages = Get-LockedCargoPackages (Join-Path $PSScriptRoot 'Cargo.lock')
$Caches = @(Get-ChildItem -LiteralPath (Join-Path $CargoHome 'registry/index') -Directory -Filter 'index.crates.io-*' |
    ForEach-Object { Join-Path $_.FullName '.cache' } | Where-Object { Test-Path -LiteralPath $_ -PathType Container })
if ($Caches.Count -ne 1) { throw 'Expected one crates.io sparse index cache. Run cargo fetch --locked with the sparse protocol.' }
$Utf8 = [Text.UTF8Encoding]::new($false, $true)
foreach ($Group in ($Packages.Values | Group-Object -Property { $_.Name })) {
    $Relative = Get-CargoIndexPath $Group.Name
    $SparsePath = Join-Path $Caches[0] $Relative
    if (!(Test-Path -LiteralPath $SparsePath -PathType Leaf)) { throw "Missing sparse index for $($Group.Name). Run cargo fetch --locked." }
    $Bytes = [IO.File]::ReadAllBytes($SparsePath)
    if ($Bytes.Length -lt 8 -or $Bytes[0] -ne 3 -or [BitConverter]::ToUInt32($Bytes, 1) -ne 2) { throw "Unsupported Cargo sparse cache format: $($Group.Name)" }
    $Records = $Utf8.GetString($Bytes, 5, $Bytes.Length - 5).Split([char]0)
    $Wanted = @{}
    foreach ($Package in $Group.Group) { $Wanted.Add($Package.Version, $Package.Checksum) }
    $Lines = [Collections.Generic.List[string]]::new()
    for ($i = 1; $i + 1 -lt $Records.Length; $i += 2) {
        $Version = $Records[$i]
        if (!$Wanted.ContainsKey($Version)) { continue }
        $Line = $Records[$i + 1]
        $Row = ConvertFrom-Json -AsHashtable -InputObject $Line
        if ($Row.name -cne $Group.Name -or $Row.vers -cne $Version -or $Row.cksum -cne $Wanted[$Version]) {
            throw "Sparse index does not match Cargo.lock: $($Group.Name) $Version"
        }
        $Lines.Add($Line)
        $Wanted.Remove($Version)
    }
    if ($Wanted.Count) { throw "Incomplete source inputs for $($Group.Name). Run cargo fetch --locked." }
    $Output = Join-Path $Destination $Relative
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Output)) | Out-Null
    [IO.File]::WriteAllLines($Output, $Lines, $Utf8)
}
