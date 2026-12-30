#Requires -Version 7.4
# Verify the *actual* paired APK rather than trusting an intermediate export.
param(
    [Parameter(Mandatory)][string]$Data,
    [Parameter(Mandatory)][string]$AndroidApk,
    [Parameter(Mandatory)][string]$Stage
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$assets = Get-Item -LiteralPath $Data
if (!$assets.PSIsContainer -or $assets.Attributes -band [IO.FileAttributes]::ReparsePoint) {
    throw 'Expected a regular exported game-data directory.'
}
$runtime = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($item in Get-ChildItem -LiteralPath $assets.FullName -Recurse -Force) {
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked game data: $item" }
    if ($item.PSIsContainer) { continue }
    $rel = [IO.Path]::GetRelativePath($assets.FullName,$item.FullName).Replace('\','/')
    if ($rel -match '(^|/)(data|logs|history|backups|diagnostics|RustProfiles|\.env[^/]*)(/|$)|\.(exe|dll|pdb|apk|zip|key|pfx|pem|jks|keystore|dhlsave)$') {
        throw "Unexpected game data: $rel"
    }
    $runtime.Add("Client/GameData/$rel",$item.FullName)
}
$android = [IO.File]::ReadAllText((Join-Path $root 'Android/buildnumber.txt')).Trim()
$windows = [IO.File]::ReadAllText((Join-Path $root 'Client/buildnumber.txt')).Trim()
if ([IO.File]::ReadAllText((Join-Path $Data 'buildnumber.txt')).Trim() -cne $windows) { throw 'Unexpected Windows build label' }
$manifest = Join-Path $Stage 'paired-apk-assets.json'
$catalog = [Collections.Generic.List[object]]::new()
$zip = [IO.Compression.ZipFile]::OpenRead($AndroidApk)
try {
    $label = $zip.GetEntry('assets/buildnumber.txt')
    if (!$label -or $label.Length -gt 128) { throw 'Missing Android build label' }
    $reader = [IO.StreamReader]::new($label.Open())
    try {
        if ($reader.ReadToEnd().Trim() -cne $android) { throw 'Unexpected Android build label' }
    } finally { $reader.Dispose() }
    foreach ($entry in $zip.Entries) {
        if (!$entry.FullName.StartsWith('assets/',[StringComparison]::Ordinal) -or !$entry.Name) { continue }
        $stream = $entry.Open()
        try { $digest = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash } finally { $stream.Dispose() }
        $catalog.Add([ordered]@{path=$entry.FullName; bytes=$entry.Length; sha256=$digest})
    }
} finally { $zip.Dispose() }
$record = [ordered]@{id='com.melodiumhouse.deathhandlite'; version=$android; apk_sha256=(Get-FileHash -LiteralPath $AndroidApk).Hash; files=$catalog}
$record | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $manifest -Encoding utf8NoBOM
& (Join-Path $root 'RustShell/Test-GameData.ps1') -Data $assets.FullName -AndroidManifest $manifest | Write-Host
return $runtime
