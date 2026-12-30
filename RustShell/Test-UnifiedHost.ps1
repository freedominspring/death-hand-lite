#Requires -Version 7.4
param(
    [Parameter(Mandatory)][string]$Executable,
    [Parameter(Mandatory)][ValidateSet('Lobby','Bunker','Colditz')][string]$Case,
    [switch]$Installed
)
$ErrorActionPreference = 'Stop'
if (!$env:TEMP -or !$env:DHLITE_MOBILE_DATA) {throw 'Set TEMP and DHLITE_MOBILE_DATA to isolated scratch and exported data'}
$exe = (Resolve-Path -LiteralPath $Executable).Path
$data = (Resolve-Path -LiteralPath $env:DHLITE_MOBILE_DATA).Path
if (Test-Path -LiteralPath (Join-Path (Split-Path $exe) 'DeathHandLiteEngine.exe')) {
    throw 'Verify the Rust host away from the legacy game.'
}
$dir = Join-Path $env:TEMP ("lite-gpu-$Case-" + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $dir
Write-Output "Evidence: $dir"
$start = [Diagnostics.ProcessStartInfo]::new($exe)
$start.UseShellExecute = $false
$start.CreateNoWindow = $true
$start.WindowStyle = 'Hidden'
$start.WorkingDirectory = $dir
$start.RedirectStandardOutput = $true
$start.RedirectStandardError = $true
$start.Environment['TEMP'] = $start.Environment['TMP'] = $dir
foreach ($key in 'DHLITE_MATCH_RECEIPT','DHLITE_CHECK_DOCK','DHLITE_SHOTGUN','DHLITE_CHECK_PLANES','DHLITE_CHECK_PACING','DHLITE_CHECK_WALLS') {
    $null = $start.Environment.Remove($key)
}
$start.Environment['DHLITE_CAPTURE_BMP'] = "$dir/capture.bmp"
$start.Environment['DHLITE_VERIFY_HUD'] = '1'
$start.Environment.Remove('DHLITE_CHECK_ACTORS') | Out-Null
if ($Case -eq 'Lobby') {
    $start.Environment['DHLITE_CHECK_ACTORS'] = '1'
    $start.ArgumentList.Add('--verify-rust-lobby')
    if (!$Installed) { $start.ArgumentList.Add($data) }
} else {
    foreach ($word in '--verify-rust-match',$data,$Case.ToLowerInvariant(),'survival') {$start.ArgumentList.Add($word)}
    $start.Environment['DHLITE_CHECK_WALLS'] = '1'
    if ($Case -eq 'Bunker') {
        $start.ArgumentList.Add('--split')
        $start.Environment['DHLITE_SHOTGUN'] = '1'
        $start.Environment['DHLITE_CHECK_PLANES'] = '1'
    } else {
        $start.Environment['DHLITE_CHECK_PACING'] = '1'
    }
    $start.Environment['DHLITE_MATCH_RECEIPT'] = "$dir/actions.tsv"
}
$p = [Diagnostics.Process]::Start($start)
$out = $p.StandardOutput.ReadToEndAsync()
$err = $p.StandardError.ReadToEndAsync()
$p.WaitForExit()
$log = $out.Result + $err.Result
[IO.File]::WriteAllText("$dir/run.log",$log)
Write-Output $log
if ($p.ExitCode -ne 0) {throw "OpenGL $Case failed: $($p.ExitCode)"}
if ($Case -eq 'Lobby') {
    $phases = [regex]::Matches($log,'(?m)^Continuous window (lobby|match|results): ([^\r\n]+)')
    $route = ($phases | ForEach-Object { $_.Groups[1].Value }) -join ' '
    $windows = @($phases | ForEach-Object { $_.Groups[2].Value } | Select-Object -Unique)
    if ($route -ne 'lobby match results lobby lobby' -or $windows.Count -ne 1) {
        throw "Window or GL context lost during $route"
    }
    if (!$log.Contains('Actor cells verified: 16')) {throw 'Missing GL actor verification'}
    if (!$log.Contains('First click opened Standings without CursorMoved')) {throw 'Missing first-click check'}
    if (!(Test-Path -LiteralPath "$dir/capture.ads-170.bmp")) { throw "Missing map handoff" }
    foreach ($id in 160..169) {
        if (!(Test-Path -LiteralPath "$dir/capture.ads-$id.bmp")) { throw "Missing actor view: $id" }
    }
}
if ($Case -ne 'Lobby' -and !$log.Contains("P1 wall pose 2:")) {throw "No moving wall test"}
if ($Case -eq 'Bunker' -and !$log.Contains("P2 wall pose 2:")) {throw "Missing P2 wall test"}
if ($Case -ne 'Colditz') {
    foreach ($seat in 1,2) {
        foreach ($name in 'Standings','Wheel') {
            if (!$log.Contains("$name held by P${seat}: changed pixels")) { throw "Missing $name isolation for seat $seat" }
        }
    }
    foreach ($id in 237,238,240,241,242,243) {
        if (!(Test-Path -LiteralPath "$dir/capture.ads-$id.bmp")) { throw "Missing split image: $id" }
    }
}
if ($Case -eq 'Lobby') {
    foreach ($stage in 'Restart read 2 human and 10 bot','Records reached','Credits and history opened','P2 farm opened','Menu save exported','Restored roster and farm loaded','Original career reopened') {
        if (!$log.Contains($stage)) { throw "Missing stage: $stage" }
    }
    if (!$log.Contains("P2 callsign, PIN and protected class verified")) {throw 'Profile controls were not verified'}
    if (!$log.Contains("Both profile histories retain their own shots")) {throw 'History details were not verified'}
    if (!$log.Contains("Find Player opened P2 history and returned to weekly records; best wave reachable")) {throw 'Find Player and wave ranking were not verified'}
    if (!$log.Contains('Grid search found renamed P2 and the original shot after restore') -or !(Test-Path -LiteralPath "$dir/capture.ads-252.bmp")) {throw 'Restored P2 search and history were not verified'}
    foreach ($id in 244..249) {
        if (!(Test-Path -LiteralPath "$dir/capture.ads-$id.bmp")) {throw "Missing records capture: $id"}
    }
    if (!$log.Contains("P2 mappings survived restore and P1 stayed independent")) {throw 'Control ownership was not verified'}
    if (!$log.Contains("Both store cards previewed without spending")) {throw 'Missing card previews'}
    if (!$log.Contains("Farm receipt viewed and closed without spending")) {throw 'Missing ledger detail check'}
    if (!$log.Contains("P2 profile creation, occupied seat and reselection verified") -or !$log.Contains("Fifth profile restored independently of the first bot")) {throw 'Profile creation and restoration were not verified'}
    if (!$log.Contains("Display menu, monitor, size, sync and FPS verified for P1 only")) {throw 'Display menu not verified'}
    if (!$log.Contains('Isolated viewports at four scales with both filters')) {throw 'Split presentation check missing'}
    if (!$log.Contains('Split kill banner: P1 vs bot 2')) {throw 'Missing split-screen kill confirmation'}
    if (!$log.Contains('Split XP track pixels changed:')) {throw 'Missing independent XP tracks'}
    if (!$log.Contains('Split diagnostics visible:')) {throw 'Missing split render diagnostics'}
    if (!$log.Contains('Field guide opened and returned') -or !(Test-Path -LiteralPath "$dir/capture.ads-251.bmp")) {throw 'Missing field guide route'}
    foreach ($stage in 'Primary profile comfort flags active in OpenGL','P1 audio master, effects, voice and subtitles verified',"Selected #75 from #60/#75/#81, other owner's #61 excluded") {
        if (!$log.Contains($stage)) {throw "Missing stage: $stage"}
    }
    foreach ($seat in 1,2) {
        if (!$log.Contains("Seat $seat damage glass coverage:")) {throw 'Missing split damage check'}
        if (!$log.Contains("Seat $seat FFA leader to tie:")) {throw 'Missing live FFA leader check'}
    }
    if (!$log.Contains('P1 text size and controller hints verified at 135% and 100%')) { throw 'Menu accessibility checks missing' }
    if (!$log.Contains('All nine map floor plans, cancel, equip and return verified')) {throw 'Missing map picker checks'}
    foreach ($stage in 'Play Again, split PIN disconnect and fresh authorization verified', 'Split launch blocked at zero and one controller, ready on slots 2 and 4', 'Both feedback fallbacks opened and returned') {
        if (!$log.Contains($stage)) { throw "Missing stage: $stage" }
    }
    foreach ($id in 189..191) {
        if (!(Test-Path -LiteralPath "$dir/capture.ads-$id.bmp")) { throw "Missing menu notice: $id" }
    }
    foreach ($id in 180..188) {
        if (!(Test-Path -LiteralPath "$dir/capture.ads-$id.bmp")) {throw "Missing floor plan: $id"}
    }
    foreach ($id in (203..236) + @(253,254,255)) {
        if (!(Test-Path -LiteralPath "$dir/capture.ads-$id.bmp")) { throw "Missing image: $id" }
    }
    $parent = @(Get-ChildItem -LiteralPath $dir -Directory -Filter 'lite-roundtrip-*')
    if ($parent.Count -ne 1) {throw 'Expected one disposable library'}
    $base = $parent[0].FullName
    if ([IO.File]::ReadAllText("$base/active-rust-career.txt") -ne 'original') {throw 'Wrong last career'}
    $copies = @(Get-ChildItem -LiteralPath "$base/careers" -Directory)
    if ($copies.Count -ne 1) {throw 'Unexpected number of restored careers'}
    $parts = @(Get-ChildItem -LiteralPath "$base/LiteRust-v1" -Recurse -File | Where-Object Name -ne '.career.lock')
    if ($parts.Count -lt 5) {throw 'Missing committed match, identity or preferences'}
    foreach ($piece in $parts) {
        $rel = [IO.Path]::GetRelativePath($base,$piece.FullName)
        if ((Get-FileHash -LiteralPath $piece.FullName).Hash -ne (Get-FileHash -LiteralPath (Join-Path $copies[0].FullName $rel)).Hash) {
            throw "Restored data changed: $rel"
        }
    }
    "Verified $($parts.Count) restored members and return to original"
} else {
    if ($Case -eq 'Bunker' -and (!$log.Contains('P2 wallet updated on both HUDs:') -or !(Test-Path -LiteralPath "$dir/capture.ads-250.bmp"))) {throw 'Missing two-seat wallet feedback'}
    if ($Case -eq 'Colditz' -and !$log.Contains('Paced redraws: 12 at 30 cap')) {throw 'Frame pacing not verified'}
    $lines=Get-Content -LiteralPath "$dir/actions.tsv"
    if ($lines[-1] -notlike '#end*') {throw 'Incomplete match journal'}
    $seats=if ($Case -eq 'Bunker') {2} else {1}
    for ($i=0; $i -lt $seats; $i++) {
        if (!($lines -match "^$i\t\d+\t\d{13}\tshot\t") -or !($lines -match "^#player\t$i\t[1-9]")) {
            throw "Seat $i did not fire"
        }
    }
}
Get-FileHash -Algorithm SHA256 -LiteralPath $exe | Select-Object -ExpandProperty Hash
