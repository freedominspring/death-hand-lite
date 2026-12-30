function Get-LockedCargoPackages([string]$Path) {
    $Lock = [IO.File]::ReadAllText($Path)
    $Packages = @{}
    foreach ($Block in ($Lock -split '\[\[package\]\]' | Select-Object -Skip 1)) {
        if ($Block -notmatch '(?m)^source\s*=') { continue }
        $Name = [regex]::Match($Block, '(?m)^name\s*=\s*"([\w-]+)"').Groups[1].Value
        $Version = [regex]::Match($Block, '(?m)^version\s*=\s*"([\w.+-]+)"').Groups[1].Value
        $Checksum = [regex]::Match($Block, '(?m)^checksum\s*=\s*"([a-f0-9]{64})"').Groups[1].Value
        if (!$Name -or !$Version -or !$Checksum -or $Block -notmatch '(?m)^source = "registry\+https://github\.com/rust-lang/crates\.io-index"\r?$') {
            throw "Unexpected external Cargo.lock entry: $Name $Version"
        }
        $Packages.Add("$Name-$Version", @{ Name=$Name; Version=$Version; Checksum=$Checksum })
    }
    if (!$Packages.Count) { throw 'No pinned crate inputs found.' }
    return $Packages
}

function Get-LockedCrateChecksums([string]$Path) {
    $Packages = Get-LockedCargoPackages $Path
    $Checksums = @{}
    foreach ($Id in $Packages.Keys) { $Checksums[$Id] = $Packages[$Id].Checksum }
    return $Checksums
}

function Get-CargoIndexPath([string]$Name) {
    $Name = $Name.ToLowerInvariant()
    switch ($Name.Length) {
        1 { "1/$Name" }
        2 { "2/$Name" }
        3 { "3/$($Name[0])/$Name" }
        default { "$($Name.Substring(0,2))/$($Name.Substring(2,2))/$Name" }
    }
}
