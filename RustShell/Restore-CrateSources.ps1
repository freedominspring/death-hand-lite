#Requires -Version 7.4
[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$CargoHome)
$ErrorActionPreference = 'Stop'
$CargoHome = [IO.Path]::GetFullPath($CargoHome)
if (Test-Path -LiteralPath $CargoHome) { throw 'Choose a fresh CargoHome to avoid replacing another build cache.' }
. (Join-Path $PSScriptRoot 'Locked-CrateSources.ps1')
$Packages = Get-LockedCargoPackages (Join-Path $PSScriptRoot 'Cargo.lock')
$Bundle = Join-Path $PSScriptRoot 'vendor-cache'
$Archives = @(Get-ChildItem -LiteralPath $Bundle -File -Filter '*.crate')
if ($Archives.Count -ne $Packages.Count) { throw "Expected $($Packages.Count) locked archives; found $($Archives.Count)." }
$Registry = Join-Path $CargoHome 'local-registry'
$Index = Join-Path $Registry 'index'
New-Item -ItemType Directory -Path $Index -Force | Out-Null
$IndexRows = @{}
foreach ($Group in ($Packages.Values | Group-Object -Property { $_.Name })) {
    $Relative = Get-CargoIndexPath $Group.Name
    $Recorded = @(Get-Content -LiteralPath (Join-Path $Bundle "index/$Relative") | Where-Object { $_ })
    $Expected = @{}
    foreach ($Package in $Group.Group) { $Expected.Add($Package.Version, $Package.Checksum) }
    foreach ($Line in $Recorded) {
        $Row = ConvertFrom-Json -AsHashtable -InputObject $Line
        if ($Row.name -cne $Group.Name -or !$Expected.ContainsKey($Row.vers) -or $Row.cksum -cne $Expected[$Row.vers]) {
            throw "Invalid or duplicate bundled registry entry for $($Group.Name)."
        }
        $Expected.Remove($Row.vers)
    }
    if ($Expected.Count) { throw "Missing bundled registry entries for $($Group.Name)." }
    $IndexRows[$Relative] = $Recorded
}
foreach ($Archive in $Archives) {
    $Package = $Packages[$Archive.BaseName]
    if (!$Package -or (Get-FileHash -LiteralPath $Archive.FullName).Hash -ne $Package.Checksum) {
        throw "Dependency archive does not match Cargo.lock: $($Archive.Name)"
    }
    [IO.File]::Copy($Archive.FullName, (Join-Path $Registry $Archive.Name))
}
foreach ($Relative in $IndexRows.Keys) {
    $Output = Join-Path $Index $Relative
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Output)) | Out-Null
    [IO.File]::WriteAllLines($Output, [string[]]$IndexRows[$Relative])
}
[IO.File]::WriteAllText((Join-Path $Index 'config.json'), '{"dl":"https://static.crates.io/crates/{crate}/{crate}-{version}.crate"}')
$PathLiteral = ConvertTo-Json -Compress ($Registry.Replace('\','/'))
$Toml = "[source.crates-io]`nreplace-with = 'bundled'`n[source.bundled]`nlocal-registry = $PathLiteral`n[net]`noffline = true`n"
[IO.File]::WriteAllText((Join-Path $CargoHome 'config.toml'), $Toml)
