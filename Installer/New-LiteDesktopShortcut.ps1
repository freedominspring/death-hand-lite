#Requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Launcher,
    [string]$ReleaseManifest,
    [string]$ExpectedRelease,
    [string]$PreviousLauncher,
    [switch]$VerifyOnly
)
$ErrorActionPreference = 'Stop'
$Launcher = (Get-Item -LiteralPath $Launcher).FullName
$LiteNames = 'DeathHandLite.exe','DeathHandLiteLauncher.exe','DeathHandLiteWindowed.exe'
if ([IO.Path]::GetFileName($Launcher) -notin $LiteNames) { throw 'Select a Lite Windows launcher.' }
$Client = [IO.Path]::GetDirectoryName($Launcher)
$Unified = Test-Path -LiteralPath (Join-Path $Client 'GameData') -PathType Container
$Required = if ($Unified) {
    'GameData/buildnumber.txt','GameData/armory.tsv','GameData/bunker/scene.dhs','GameData/colditz/scene.dhs'
} else {
    'DeathHandLiteEngine.exe','content/dead_signal_content.json'
}
foreach ($Name in @($Required) + 'assets/death_hand_lite.ico') {
    if (!(Test-Path -LiteralPath (Join-Path $Client $Name) -PathType Leaf)) { throw "Incomplete Lite client: $Name" }
}
if ($Unified -or $ReleaseManifest -or $ExpectedRelease) {
    if (!$Unified -or !$ReleaseManifest -or !$ExpectedRelease -or [IO.Path]::GetFileName($Launcher) -ne 'DeathHandLite.exe') {
        throw 'Standalone Lite needs its release executable, game data, exact UTC release and manifest.'
    }
    $Receipt = Get-Content -Raw -LiteralPath $ReleaseManifest | ConvertFrom-Json
    if ($Receipt.UnifiedRust -ne $true -or $Receipt.Release -cne $ExpectedRelease -or
        $ExpectedRelease -cnotmatch '^\d+\.\d+\.\d+\+\d{8}T\d{6}Z$' -or
        (Get-Content -LiteralPath (Join-Path $Client 'VERSION.txt')) -cnotcontains "Release: $ExpectedRelease" -or
        [IO.File]::ReadAllText((Join-Path $Client 'GameData/buildnumber.txt')).Trim() -cne $ExpectedRelease) {
        throw 'Lite version mismatch. Desktop unchanged.'
    }
    if ((Get-FileHash -LiteralPath $Launcher -Algorithm SHA256).Hash -ne $Receipt.ExecutableSha256) {
        throw 'Lite launcher mismatch. Desktop unchanged.'
    }
    $Files = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($File in $Receipt.RuntimeFiles) {
        if ($File.Path -notmatch '^Client/(VERSION\.txt|assets/death_hand_lite\.ico|GameData/.+)$') {
            throw "Unexpected Lite runtime member: $($File.Path)"
        }
        $Files.Add($File.Path.Substring(7),$File)
    }
    $Names = @('VERSION.txt','assets/death_hand_lite.ico') + @(
        foreach ($Entry in Get-ChildItem -LiteralPath (Join-Path $Client 'GameData') -Force -Recurse) {
            if ($Entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked game data: $Entry" }
            if (!$Entry.PSIsContainer) { [IO.Path]::GetRelativePath($Client,$Entry.FullName).Replace('\','/') }
        }
    )
    if ($Files.Count -ne $Names.Count) { throw 'Lite runtime count mismatch. Desktop unchanged.' }
    foreach ($Name in $Names) {
        $File = $Files[$Name]
        $Item = Get-Item -LiteralPath (Join-Path $Client $Name)
        if (!$File -or $Item.Length -ne $File.Length -or
            (Get-FileHash -LiteralPath $Item.FullName -Algorithm SHA256).Hash -ne $File.Sha256) {
            throw "Lite runtime mismatch: $Name. Desktop unchanged."
        }
    }
    Write-Host "Verified $ExpectedRelease and $($Files.Count) runtime members plus launcher."
}
if ($VerifyOnly) { return }
$Desktop = [Environment]::GetFolderPath([Environment+SpecialFolder]::DesktopDirectory)
$Link = Join-Path $Desktop 'Death Hand Lite.lnk'
$Shell = New-Object -ComObject WScript.Shell
$Shortcut = $Shell.CreateShortcut($Link)
if (Test-Path -LiteralPath $Link) {
    $Existing = $Shortcut.TargetPath
    if (!$Existing -or [IO.Path]::GetFileName($Existing) -notin $LiteNames -or
        ($PreviousLauncher -and $Existing -ne [IO.Path]::GetFullPath($PreviousLauncher))) {
        throw 'The existing Death Hand Lite shortcut points to a different program. It was not changed.'
    }
    if ($Unified -and $Launcher -ne $Existing -and !$PreviousLauncher) {
        throw 'Pass -PreviousLauncher with the confirmed current Lite path before switching copies.'
    }
} elseif ($PreviousLauncher) {
    throw 'The expected Lite shortcut is no longer present.'
}
$Shortcut.TargetPath = $Launcher
$Shortcut.Arguments = ''
$Shortcut.WorkingDirectory = $Client
$Shortcut.Description = 'Death Hand Lite | Offline solo and split-screen | Melodium House'
$Shortcut.IconLocation = "$(Join-Path $Client 'assets/death_hand_lite.ico'),0"
$Shortcut.Save()
$Actual = $Shell.CreateShortcut($Link)
if ($Actual.TargetPath -ne $Launcher -or $Actual.WorkingDirectory -ne $Client -or $Actual.Arguments) {
    throw 'Lite desktop shortcut readback failed.'
}
Get-Item -LiteralPath $Link
