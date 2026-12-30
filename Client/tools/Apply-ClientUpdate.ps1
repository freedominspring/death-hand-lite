param([string]$ClientDir, [string]$ZipPath, [string]$ExeName, [string]$ExpectedVersion, [string]$ExpectedSha256, [int]$ParentPid, [switch]$ValidateOnly)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
if ($ExeName -notin @('DeadSignalNative.exe','DeadSignalLocal.exe') -or
    $ExpectedVersion -notmatch '\A[0-9]+(?:\.[0-9]+){1,3}\z' -or $ExpectedSha256 -notmatch '\A[0-9a-fA-F]{64}\z') { throw 'Invalid trusted update arguments.' }
$client = [IO.Path]::GetFullPath($ClientDir).TrimEnd('\')
if ($client.Length -lt 5 -or $client -eq [IO.Path]::GetPathRoot($client).TrimEnd('\')) { throw 'Choose a dedicated client folder.' }

function Resolve-UpdatePath([string]$Root, [string]$Relative) {
    $target = [IO.Path]::GetFullPath((Join-Path $Root $Relative))
    if (-not $target.StartsWith($Root.TrimEnd('\') + '\',[StringComparison]::OrdinalIgnoreCase)) { throw 'Update path escaped client folder.' }
    for ($item = $target; $item; $item = [IO.Path]::GetDirectoryName($item)) {
        if (Test-Path -LiteralPath $item) {
            if ((Get-Item -LiteralPath $item -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked update paths are not allowed.' }
        }
    }
    return $target
}

$input = [IO.File]::Open($ZipPath, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
$archive = $null
$form = $null
$extract = $null
try {
    if ($input.Length -gt 8GB) { throw 'Update ZIP exceeds size limit.' }
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $actual = ([BitConverter]::ToString($sha.ComputeHash($input))).Replace('-','').ToLowerInvariant() } finally { $sha.Dispose() }
    if ($actual -ne $ExpectedSha256.ToLowerInvariant()) { throw 'Update changed after download. No files installed.' }
    $input.Position = 0
    $archive = [IO.Compression.ZipArchive]::new($input, [IO.Compression.ZipArchiveMode]::Read, $true)
    if ($archive.Entries.Count -gt 50000) { throw 'Too many update files.' }
    $seen = @{}
    $total = 0L
    foreach ($entry in $archive.Entries) {
        $name = $entry.FullName.Replace('\','/')
        $isDirectory = $name.EndsWith('/')
        $normalized = $name.TrimEnd('/')
        $parts = $normalized.Split('/')
        if (-not $normalized -or $name.StartsWith('/') -or $name.Contains(':')) { throw "Unsafe update entry: $name" }
        foreach ($part in $parts) {
            if (-not $part -or $part -in @('.','..') -or $part.EndsWith('.') -or $part.EndsWith(' ') -or
                $part.IndexOfAny([IO.Path]::GetInvalidFileNameChars()) -ge 0 -or
                $part.Split('.')[0] -match '\A(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])\z' -or
                $part -match '\A(data|history|backups|logs|\.env.*)\z') { throw "Unsafe update entry: $name" }
        }
        if (($entry.ExternalAttributes -band 1024) -ne 0 -or (($entry.ExternalAttributes -shr 16) -band 61440) -eq 40960) { throw 'Linked ZIP entry refused.' }
        if ($seen.ContainsKey($normalized)) { throw "Duplicate update entry: $name" }
        $seen[$normalized] = $true
        $root = $parts[0]
        $allowed = $root -in @('assets','content') -or ($normalized -eq 'tools/Apply-ClientUpdate.ps1') -or
            ($parts.Length -eq 1 -and ($normalized -eq $ExeName -or $normalized -eq 'VERSION.txt' -or
                $normalized -match '\A(README.*\.md|run[^/]*\.ps1|[^/]+\.dll|[^/]+\.config)\z')) -or ($isDirectory -and $normalized -eq 'tools')
        if (-not $allowed) { throw "Update cannot modify private/unexpected file: $name" }
        $null = Resolve-UpdatePath $client $normalized
        $total += $entry.Length
        if ($entry.Length -gt 2GB -or $total -gt 16GB) { throw 'Expanded update exceeds size limit.' }
    }
    if (-not $seen.ContainsKey($ExeName) -or -not $seen.ContainsKey('VERSION.txt')) { throw 'Incomplete client package.' }
    $versionEntry = $archive.GetEntry('VERSION.txt')
    if (-not $versionEntry -or $versionEntry.Length -gt 4096) { throw 'Invalid version metadata.' }
    $reader = [IO.StreamReader]::new($versionEntry.Open())
    try { $version = $reader.ReadToEnd().Trim() } finally { $reader.Dispose() }
    if ($version -match '(?m)^Version:\s*([0-9]+(?:\.[0-9]+)+)') { $version = $Matches[1] }
    if ($version -ne $ExpectedVersion) { throw 'Package VERSION.txt does not match the signed release.' }
    if ($ValidateOnly) { Write-Output 'Update hash/path/size/version validation PASS'; return }

    Add-Type -AssemblyName System.Windows.Forms
    Add-Type -AssemblyName System.Drawing
    $form = New-Object Windows.Forms.Form
    $form.Text = 'Death Hand Update'
    $form.ClientSize = New-Object Drawing.Size(500,110)
    $form.StartPosition = 'CenterScreen'
    $form.ControlBox = $false
    $label = New-Object Windows.Forms.Label
    $label.SetBounds(16,16,468,24)
    $bar = New-Object Windows.Forms.ProgressBar
    $bar.SetBounds(16,56,468,24)
    $form.Controls.AddRange(@($label,$bar))
    $form.Show()
    $extract = Resolve-UpdatePath $client ('update_cache\stage_' + [guid]::NewGuid().ToString('N'))
    $label.Text = 'Waiting for the game to close...'
    for ($i=0; $i -lt 80 -and (Get-Process -Id $ParentPid -ErrorAction SilentlyContinue); $i++) {
        [Windows.Forms.Application]::DoEvents()
        Start-Sleep -Milliseconds 500
    }
    if (Get-Process -Id $ParentPid -ErrorAction SilentlyContinue) { throw 'Game is still running. No files replaced.' }
    $label.Text = 'Extracting verified update...'
    [Windows.Forms.Application]::DoEvents()
    New-Item -ItemType Directory -Path $extract | Out-Null
    foreach ($entry in $archive.Entries) {
        if ($entry.FullName.EndsWith('/')) { continue }
        $target = Resolve-UpdatePath $extract $entry.FullName.Replace('/','\')
        New-Item -ItemType Directory -Force -Path ([IO.Path]::GetDirectoryName($target)) | Out-Null
        $source = $entry.Open()
        $output = [IO.File]::Open($target,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
        try { $source.CopyTo($output) } finally { $output.Dispose(); $source.Dispose() }
    }
    $files = @(Get-ChildItem -LiteralPath $extract -File -Recurse)
    # Refuse locked or linked targets before replacing any file.
    foreach ($file in $files) {
        $relative = $file.FullName.Substring($extract.Length+1)
        $target = Resolve-UpdatePath $client $relative
        if (Test-Path -LiteralPath $target) {
            $lock = [IO.File]::Open($target,[IO.FileMode]::Open,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None)
            $lock.Dispose()
        }
    }
    $count = 0
    foreach ($file in $files) {
        $relative = $file.FullName.Substring($extract.Length+1)
        $target = Resolve-UpdatePath $client $relative
        New-Item -ItemType Directory -Force -Path ([IO.Path]::GetDirectoryName($target)) | Out-Null
        Copy-Item -LiteralPath $file.FullName -Destination $target -Force
        $count++
        $bar.Value = [int](100*$count/[Math]::Max(1,$files.Count))
        $label.Text = "Installing $count / $($files.Count) files"
        [Windows.Forms.Application]::DoEvents()
    }
    $label.Text = 'Update complete. Starting game...'
    Start-Process -FilePath (Join-Path $client $ExeName) -WorkingDirectory $client -WindowStyle Hidden
} catch {
    if ($form) { [Windows.Forms.MessageBox]::Show($_.Exception.Message + [Environment]::NewLine + 'Retry the update before playing.','Update failed') | Out-Null }
    throw
} finally {
    if ($archive) { $archive.Dispose() }
    $input.Dispose()
    if ($form) { $form.Close(); $form.Dispose() }
    if ($extract) {
        $resolved = Resolve-UpdatePath $client $extract.Substring($client.Length+1)
        $allowedRoot = [IO.Path]::GetFullPath((Join-Path $client 'update_cache')) + '\'
        if ($resolved.StartsWith($allowedRoot,[StringComparison]::OrdinalIgnoreCase) -and (Test-Path -LiteralPath $resolved)) {
            Remove-Item -LiteralPath $resolved -Recurse -Force
        }
    }
}
