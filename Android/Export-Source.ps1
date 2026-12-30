param(
    [Parameter(Mandatory)][string]$OutputZip,
    [Parameter(Mandatory)][string]$StageDirectory
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (Test-Path -LiteralPath $OutputZip) { throw 'Choose a new output archive.' }
if (Test-Path -LiteralPath $StageDirectory) { throw 'Choose a new staging directory.' }
$revision = (& git -C $root rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0 -or $revision -notmatch '^[0-9a-f]{40}$') { throw 'No verified source revision.' }
$stage = (New-Item -Path $StageDirectory -ItemType Directory).FullName
$sourceZip = Join-Path $stage 'committed-source.zip'

# Export only the tracked inputs used by Build.ps1 and its test scripts.
$names = @('Android','RustShell','Client','Branding','Installer','BUILD.md','README_FIRST.txt','RELEASE_CHECKS.md','LICENSE.txt','THIRD_PARTY_NOTICES.txt','COMPETITIVE_UPDATE.md','ANDROID_PARITY.md','PATCH_NOTES.md','RUST_SHELL.md','SAVE_TRANSFER.md','UNIFIED_ENGINE.md','PRE_CONVERSION_ROLLBACK.md')
$tracked = & git -C $root -c core.quotepath=false ls-tree -r --name-only $revision -- @names
if ($LASTEXITCODE -ne 0) { throw 'Could not enumerate tracked source paths.' }
$private = '(^|/)(\.env[^/]*|data|diagnostics|node_modules|target|crash_symbols|saves|profiles)(/|$)|\.(keystore|jks|pfx|p12|key|pem|dpapi|apk|exe|pdb|zip)$'
if ($tracked -match $private) { throw 'Unexpected private or generated path in the source selection.' }
& git -C $root archive --format=zip "--output=$sourceZip" $revision -- @names
if ($LASTEXITCODE -ne 0) { throw 'Git source export failed.' }

Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($sourceZip)
try {
    $files = @($archive.Entries | Where-Object Name)
    if (Compare-Object @($tracked | Sort-Object) @($files.FullName | Sort-Object) -CaseSensitive) {
        throw 'Git export file list does not match the committed file list.'
    }
    $history = foreach ($entry in $files | Sort-Object FullName) {
        $stream = $entry.Open()
        try { $hash = (Get-FileHash -InputStream $stream).Hash }
        finally { $stream.Dispose() }
        [ordered]@{path=$entry.FullName;bytes=$entry.Length;sha256=$hash}
    }
} finally { $archive.Dispose() }

$part = "$OutputZip.partial"
if (Test-Path -LiteralPath $part) { throw 'Stale output from another operation.' }
Move-Item -LiteralPath $sourceZip -Destination $part
$archive = [IO.Compression.ZipFile]::Open($part,[IO.Compression.ZipArchiveMode]::Update)
try {
    $provenance = $archive.CreateEntry('ANDROID_SOURCE_REVISION.txt')
    $writer = [IO.StreamWriter]::new($provenance.Open())
    try { $writer.WriteLine($revision) } finally { $writer.Dispose() }
    $list = $archive.CreateEntry('ANDROID_SOURCE_FILES.json')
    $writer = [IO.StreamWriter]::new($list.Open())
    try { $writer.Write(([ordered]@{revision=$revision;files=@($history)} | ConvertTo-Json -Depth 5)) }
    finally { $writer.Dispose() }
} finally { $archive.Dispose() }

$archive = [IO.Compression.ZipFile]::OpenRead($part)
try {
    foreach ($file in $history) {
        $entry = $archive.GetEntry($file.path)
        if (!$entry -or $entry.Length -ne $file.bytes) { throw "Missing source file $($file.path)" }
        $stream = $entry.Open()
        try { $check = (Get-FileHash -InputStream $stream).Hash } finally { $stream.Dispose() }
        if ($check -ne $file.sha256) { throw "Changed source file $($file.path)" }
    }
} finally { $archive.Dispose() }
Move-Item -LiteralPath $part -Destination $OutputZip
Get-FileHash -LiteralPath $OutputZip
