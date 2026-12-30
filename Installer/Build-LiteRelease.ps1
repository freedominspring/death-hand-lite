[CmdletBinding()]
param([string]$OutputDirectory = "", [switch]$TestInstaller, [Parameter(Mandatory)][string]$AndroidBundle, [switch]$Unified)
#Requires -Version 7.4
$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$Root = Split-Path $PSScriptRoot -Parent
$AndroidBundle = (Resolve-Path -LiteralPath $AndroidBundle).ProviderPath
$BundleManifest = Join-Path $AndroidBundle 'android-companion.json'
$SameTreeAndroid = Test-Path -LiteralPath $BundleManifest -PathType Leaf
if ($Unified -and (!$SameTreeAndroid -or !$TestInstaller)) {
    throw 'The standalone Rust candidate requires the same-commit Android companion and -TestInstaller.'
}
$AndroidLock = Get-Content -LiteralPath $(if($SameTreeAndroid){$BundleManifest}else{Join-Path $PSScriptRoot 'android-companion.json'}) -Raw | ConvertFrom-Json
if ($SameTreeAndroid) {
    $ExpectedCompanions=@('DeathHandLite-Android-Candidate.apk','DeathHandLite-Android-Source.zip')
    if (@($AndroidLock.Files).Count -ne 2 -or (Compare-Object @($AndroidLock.Files.Name) $ExpectedCompanions -CaseSensitive)) {
        throw "Unexpected Android companion file names."
    }
}
foreach ($Entry in $AndroidLock.Files) {
    if ((Get-FileHash -LiteralPath (Join-Path $AndroidBundle $Entry.Name)).Hash -ne $Entry.Sha256) {
        throw "Matching Android companion required: $($Entry.Name)"
    }
}
if (!$OutputDirectory) { $OutputDirectory = Join-Path $Root "artifacts" }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
$ExportedSource = $null
if (Test-Path -LiteralPath (Join-Path $Root ".git")) {
    $SourceCommit = (& git -C $Root rev-parse HEAD).Trim()
    if ($LASTEXITCODE -or $SourceCommit -notmatch '^[a-f0-9]{40}$') { throw "A committed source tree is required." }
    if ((& git -C $Root status --porcelain) -or $LASTEXITCODE) { throw "Commit the exact source before packaging." }
    $Paths = @(& git -C $Root -c core.quotepath=false ls-files)
    if ($LASTEXITCODE) { throw "Cannot enumerate committed source." }
} else {
    $ExportedSource = Get-Content -LiteralPath (Join-Path $Root "source-manifest.json") -Raw | ConvertFrom-Json
    $SourceCommit = $ExportedSource.SourceCommit
    if ($ExportedSource.Product -ne 'Death Hand Lite' -or $SourceCommit -notmatch '^[a-f0-9]{40}$') {
        throw "Missing matching source provenance."
    }
    $Paths = @($ExportedSource.Files | ForEach-Object { $_.Path })
    foreach ($File in $ExportedSource.Files) {
        if ($File.Path -match '(^/|(^|/)\.\.(/|$)|[:\\])') { throw "Unsafe manifest path." }
        if ((Get-FileHash -LiteralPath (Join-Path $Root $File.Path) -Algorithm SHA256).Hash -ne $File.Sha256) {
            throw "Extracted source does not match the recorded revision: $($File.Path)"
        }
    }
}
$Client = Join-Path $Root "Client"
$Version = [regex]::Match([IO.File]::ReadAllText((Join-Path $Client "VERSION.txt")), '(?m)^Version: ([0-9.]+)\r?$').Groups[1].Value
if (!$Version) { throw "Missing Client/VERSION.txt version." }
$BuildFile=Join-Path $Client 'buildnumber.txt'
$Release=[IO.File]::ReadAllText($BuildFile).Trim()
if ($Release -cnotmatch ('^'+[regex]::Escape($Version)+'\+([0-9]{8}T[0-9]{6}Z)$')) {throw 'Missing dated Windows release'}
$Stamp=$Matches[1]
$Created=[DateTime]::ParseExact($Stamp,"yyyyMMdd'T'HHmmss'Z'",[CultureInfo]::InvariantCulture)
$VersionRows=Get-Content (Join-Path $Client 'VERSION.txt')
if ($VersionRows -cnotcontains "Release: $Release" -or
    $VersionRows -cnotcontains ('Created UTC: '+$Created.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'")) -or
    !(Select-String -Quiet -SimpleMatch -Pattern "+$Stamp" -LiteralPath (Join-Path $Client 'GameBranding.cs'))) {throw 'Windows UTC labels differ'}
$Compiler = "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$Stage = Join-Path $OutputDirectory ("candidate-" + $Version + "-" + [Guid]::NewGuid().ToString("N").Substring(0, 8))
New-Item -ItemType Directory -Path $Stage -Force | Out-Null
$Volume = [IO.DriveInfo]::new([IO.Path]::GetPathRoot($Stage))
$SourceBytes = ($Paths | ForEach-Object { (Get-Item -LiteralPath (Join-Path $Root $_)).Length } | Measure-Object -Sum).Sum
$Needed = 12L * $SourceBytes + 512MB
if ($Volume.AvailableFreeSpace -lt $Needed) { throw "Candidate staging and verification need up to $Needed bytes free." }
$env:TEMP = $Stage
$env:TMP = $Stage
$RustManifest = Join-Path $Root 'RustShell/Cargo.toml'
if (!$env:CARGO_TARGET_DIR) { $env:CARGO_TARGET_DIR = Join-Path $Stage 'rust-build' }
$env:CARGO_TARGET_DIR = [IO.Path]::GetFullPath($env:CARGO_TARGET_DIR)
if (!$env:CARGO_HOME) { $env:CARGO_HOME = Join-Path $OutputDirectory 'cargo-cache' }
$ExportedRustCache = Join-Path $Root 'RustShell/vendor-cache'
if ($ExportedSource -and (Test-Path -LiteralPath $ExportedRustCache)) {
    $env:CARGO_HOME = Join-Path $Stage 'offline-cargo'
    & (Join-Path $Root 'RustShell/Restore-CrateSources.ps1') -CargoHome $env:CARGO_HOME
    $env:CARGO_NET_OFFLINE = 'true'
    $Paths = @($Paths | Where-Object { $_ -notlike 'RustShell/vendor-cache/*' })
}

function Write-Json([string]$Path, $Value) {
    [IO.File]::WriteAllText($Path, (ConvertTo-Json -InputObject $Value -Depth 8), [Text.UTF8Encoding]::new($false))
}
function File-Hash([string]$Path) { return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant() }
function Add-ZipFile($Archive, [string]$Path, [string]$Name, $Compression = [IO.Compression.CompressionLevel]::Fastest) {
    [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($Archive, $Path, $Name, $Compression) | Out-Null
}
function Add-ZipAsset($Archive, [string]$Path, [string]$Name, [Security.Cryptography.SHA256]$Hasher) {
    $Entry = $Archive.CreateEntry($Name, [IO.Compression.CompressionLevel]::Fastest)
    $Output = $Entry.Open()
    try {
        $Hashing = [Security.Cryptography.CryptoStream]::new($Output, $Hasher, [Security.Cryptography.CryptoStreamMode]::Write, $true)
        try {
            $InputFile = [IO.File]::OpenRead($Path)
            try { $InputFile.CopyTo($Hashing) } finally { $InputFile.Dispose() }
            $Hashing.FlushFinalBlock()
            return [Convert]::ToHexString($Hasher.Hash).ToLowerInvariant()
        } finally { $Hashing.Dispose() }
    } finally { $Output.Dispose() }
}
function Compile-Installer([string]$Target, [string]$Name, [string]$Defines) {
    if ($Unified) { $Defines += ',UNIFIED' }
    $Out = Join-Path $Stage $Name
    $Args = @('/nologo','/optimize+','/platform:x64',"/target:$Target","/define:$Defines","/out:$Out",
        ('/win32icon:' + (Join-Path $Client 'assets/death_hand_lite.ico')),
        '/r:System.dll','/r:System.Core.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll',
        '/r:System.Web.Extensions.dll','/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll',
        (Join-Path $PSScriptRoot "DeathHandInstaller.cs"),(Join-Path $PSScriptRoot "SetupVersion.cs"))
    & $Compiler @Args
    if ($LASTEXITCODE) { throw "Installer compile failed for $Name." }
}

. (Join-Path $Root 'RustShell/Locked-CrateSources.ps1')
$LockedCrates = Get-LockedCrateChecksums (Join-Path $Root 'RustShell/Cargo.lock')
$CratePaths = @{}
$RegistryCache = if ($ExportedSource) { $ExportedRustCache } else { Join-Path $env:CARGO_HOME 'registry/cache' }
$RegistryArchives = Get-ChildItem -LiteralPath $RegistryCache -Filter '*.crate' -Recurse -File | Group-Object -Property BaseName -AsHashTable -AsString
foreach ($Crate in $LockedCrates.Keys) {
    $Found = @($RegistryArchives[$Crate] | Where-Object { $_ })
    if ($Found.Count -ne 1 -or (File-Hash $Found[0].FullName) -ne $LockedCrates[$Crate]) {
        throw "Missing, ambiguous or corrupt locked dependency archive: $Crate. Fetch the complete lockfile with 'cargo fetch --locked --manifest-path RustShell/Cargo.toml' before packaging."
    }
    $CratePaths["RustShell/vendor-cache/$Crate.crate"] = $Found[0].FullName
}
$CrateBytes = ($CratePaths.Values | ForEach-Object { (Get-Item -LiteralPath $_).Length } | Measure-Object -Sum).Sum
if ($Volume.AvailableFreeSpace -lt ($Needed + 12L * $CrateBytes)) { throw 'Insufficient free space for candidate packaging and dependency restoration.' }
$IndexRoot = if ($ExportedSource) { Join-Path $ExportedRustCache 'index' } else {
    $Index = Join-Path $Stage 'cargo-registry-index'
    & (Join-Path $Root 'RustShell/Export-CrateIndex.ps1') -CargoHome $env:CARGO_HOME -Destination $Index
    $Index
}
foreach ($File in (Get-ChildItem -LiteralPath $IndexRoot -File -Recurse)) {
    $Relative = [IO.Path]::GetRelativePath($IndexRoot, $File.FullName).Replace('\','/')
    $CratePaths["RustShell/vendor-cache/index/$Relative"] = $File.FullName
}

if ($Unified) {
    $Export = Join-Path $Stage 'windows-runtime'
    & (Join-Path $Root 'RustShell/Export-GameData.ps1') -StageDirectory $Export
    $GameFiles = & (Join-Path $PSScriptRoot 'Get-UnifiedRuntime.ps1') -Stage $Stage -Data (Join-Path $Export 'data') -AndroidApk (Join-Path $AndroidBundle 'DeathHandLite-Android-Candidate.apk')
    & cargo build --manifest-path $RustManifest --locked --release --offline --features unified
} else {
    $EngineStage = (New-Item -Path (Join-Path $Stage 'engine-build') -ItemType Directory).FullName
    foreach ($AssetFolder in 'assets','content') {
        New-Item -ItemType Junction -Path (Join-Path $EngineStage $AssetFolder) -Target (Join-Path $Client $AssetFolder) | Out-Null
    }
    & (Join-Path $Client "build_local.ps1") -TestOutputDirectory $EngineStage
    $BuiltEngine = Join-Path $EngineStage "DeathHandLiteTest.exe"
    & $BuiltEngine --lite-selftest
    if ($LASTEXITCODE) { throw "Lite self-tests failed." }
    & $BuiltEngine --lite-search-selftest
    if ($LASTEXITCODE) { throw "Lite Search and Destroy rules tests failed." }
    & $BuiltEngine --lite-team-selftest
    if ($LASTEXITCODE) { throw "Lite team deployment map checks failed." }
    & $BuiltEngine --lite-save-selftest
    if ($LASTEXITCODE) { throw "Lite save transfer tests failed." }
    & cargo build --manifest-path $RustManifest --locked --release --offline
}
if ($LASTEXITCODE) { throw "Rust Windows gameplay shell build failed." }

$Paths = @($Paths) + @($CratePaths.Keys | Sort-Object)
function Source-File([string]$Path) {
    if ($CratePaths.ContainsKey($Path)) { return $CratePaths[$Path] }
    return Join-Path $Root $Path
}
$Launcher = Join-Path $env:CARGO_TARGET_DIR 'release/death-hand-lite-shell.exe'
if (!$TestInstaller) {
    & (Join-Path $PSScriptRoot 'Invoke-LiteSmoke.ps1') -Launcher $Launcher -Engine $BuiltEngine -Fixture (Join-Path $Stage 'rust-game-test')
}
function Runtime-File([string]$Path) {
    if ($Path -eq 'Client/DeathHandLite.exe') { return $Launcher }
    if ($Unified -and $GameFiles.ContainsKey($Path)) { return $GameFiles[$Path] }
    if ($Path -eq 'Client/DeathHandLiteEngine.exe') { return $BuiltEngine }
    return Join-Path $Root $Path
}
if ($SameTreeAndroid -and ($AndroidLock.Revision -cne $SourceCommit -or $AndroidLock.Version -notmatch ('^'+[regex]::Escape($Version)+'-dev[0-9]+\+'+$Stamp+'$'))) {
    throw "Android companion release and committed Windows source must match."
}
if (!$SameTreeAndroid -and $Version -ne '0.1.6') { throw "Provide the exact Android companion manifest beside the APK and source." }
if ((Get-Content -LiteralPath (Join-Path $PSScriptRoot "SetupVersion.cs") -Raw) -notmatch
    ('AssemblyInformationalVersion\("{0}"\)' -f [regex]::Escape($Version))) { throw "Setup version does not match the client." }
Compile-Installer winexe 'DeathHandLite-Setup.exe' 'LITE'
Compile-Installer winexe 'Uninstall.exe' 'LITE,UNINSTALLER'
if ($TestInstaller) {
    Compile-Installer exe 'SetupTest.exe' 'LITE'
    & (Join-Path $Stage 'SetupTest.exe') --selftest
    if ($LASTEXITCODE) { throw "Installer policy self-test failed." }
}

$SourceRoot = "Source/$Version"
$SetupPath = Join-Path $Stage 'DeathHandLite-Latest-Setup.zip'
$ItchPath = Join-Path $Stage 'DeathHandLite-Latest-Itch.zip'
$RuntimePath = Join-Path $Stage 'runtime.zip'
$PayloadPath = Join-Path $Stage 'lite-payload.zip'
$ManifestPath = Join-Path $Stage 'release-manifest.json'
$SourceManifestPath = Join-Path $Stage 'source-manifest.json'
$ClientFiles = @($Paths | Where-Object { $_ -match '^Client/(content/|assets/|VERSION\.txt$)' })
$EnginePath = 'Client/DeathHandLiteEngine.exe'
$Generated = @('Client/DeathHandLite.exe',$EnginePath)
if ($Unified) {
    $ClientFiles = @('Client/VERSION.txt','Client/assets/death_hand_lite.ico')
    $EnginePath = 'Client/DeathHandLite.exe'
    $Generated = @($EnginePath) + @($GameFiles.Keys | Sort-Object)
}
$Runtime = @($ClientFiles) + $Generated
$ClientSet = [Collections.Generic.HashSet[string]]::new([string[]]$ClientFiles, [StringComparer]::Ordinal)
$Assets = [Collections.Generic.List[object]]::new()
$Sources = [Collections.Generic.List[object]]::new()
Write-Host "Hashing $($Paths.Count) source files and building the runtime ZIP in one pass..."
$RuntimeHashes = @{}
$Zip = [IO.Compression.ZipFile]::Open($RuntimePath, 'Create')
$Hasher = [Security.Cryptography.SHA256]::Create()
try {
    foreach ($Path in $Paths) {
        if ($Path -match '(?i)\.(exe|dll|pdb|apk|zip|key|pfx|pem|jks|keystore)$' -or $Path -match '(?i)(^|/)(\.git|data|logs|history|backups|diagnostics|\.env[^/]*)(/|$)') {
            throw "Unexpected private or generated package path: $Path"
        }
        $Item = Get-Item -LiteralPath (Source-File $Path)
        if ($Item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point: $Path" }
        $Record = [ordered]@{Path=$Path; Length=$Item.Length}
        if ($ClientSet.Contains($Path)) {
            $Record.ClientPath = $Path.Substring(7)
            $Record.Sha256 = Add-ZipAsset $Zip $Item.FullName $Record.ClientPath $Hasher
            $RuntimeHashes.Add($Path, $Record.Sha256)
            $Assets.Add([pscustomobject]@{Path=$Path; Sha256=$Record.Sha256; Length=$Record.Length})
        } else {
            $Record.Sha256 = File-Hash $Item.FullName
            $Record.PayloadPath = "$SourceRoot/$Path"
        }
        $Sources.Add([pscustomobject]$Record)
    }
    foreach ($Path in $Generated) {
        $InputPath = Runtime-File $Path
        $Hash = Add-ZipAsset $Zip $InputPath $Path.Substring(7) $Hasher
        $RuntimeHashes.Add($Path, $Hash)
        if ($Unified -and $GameFiles.ContainsKey($Path)) {
            $Assets.Add([pscustomobject]@{Path=$Path; Sha256=$Hash; Length=(Get-Item -LiteralPath $InputPath).Length})
        }
    }
} finally {
    $Zip.Dispose()
    $Hasher.Dispose()
}
Write-Json $SourceManifestPath @{Release=$Release; CreatedUtc=$Stamp; Schema=1; Product='Death Hand Lite'; Version=$Version; SourceCommit=$SourceCommit; Files=$Sources}
Write-Json $ManifestPath @{Version=$Version; Release=$Release; CreatedUtc=$Stamp; SourceCommit=$SourceCommit; Upstream='ac1208a37da0b287b04df22983dafc3ceed2f5e1';
    ExecutableSha256=$RuntimeHashes['Client/DeathHandLite.exe']; EngineSha256=$RuntimeHashes[$EnginePath]; RuntimeFiles=$Assets;
    UnifiedRust=[bool]$Unified;
    SourceManifestSha256=(File-Hash $SourceManifestPath)}

$PayloadRecord = Join-Path $Stage 'payload.json'
Write-Json $PayloadRecord @{Version=$Version; ClientPackage='Client/runtime.zip'; ClientSha256=(File-Hash $RuntimePath);
    SourceManifest="$SourceRoot/manifest.json"; SourceManifestSha256=(File-Hash $SourceManifestPath)}
$Zip = [IO.Compression.ZipFile]::Open($PayloadPath, 'Create')
try {
    Add-ZipFile $Zip $PayloadRecord 'payload.json'
    Add-ZipFile $Zip $RuntimePath 'Client/runtime.zip' ([IO.Compression.CompressionLevel]::NoCompression)
    Add-ZipFile $Zip $SourceManifestPath "$SourceRoot/manifest.json"
    Add-ZipFile $Zip (Join-Path $Stage "Uninstall.exe") 'Uninstall.exe'
    foreach ($Path in @('README_FIRST.txt','LICENSE.txt','THIRD_PARTY_NOTICES.txt')) { Add-ZipFile $Zip (Join-Path $Root $Path) $Path }
    foreach ($File in $Sources) {
        if (!$ClientSet.Contains($File.Path)) { Add-ZipFile $Zip (Source-File $File.Path) "$SourceRoot/$($File.Path)" }
    }
} finally { $Zip.Dispose() }
Write-Host 'Building setup and itch ZIPs...'
$Zip = [IO.Compression.ZipFile]::Open($SetupPath, 'Create')
try {
    Add-ZipFile $Zip (Join-Path $Stage 'DeathHandLite-Setup.exe') 'DeathHandLite-Setup.exe'
    Add-ZipFile $Zip $PayloadPath 'data/lite-payload.zip' ([IO.Compression.CompressionLevel]::NoCompression)
    foreach ($Entry in $AndroidLock.Files) {
        Add-ZipFile $Zip (Join-Path $AndroidBundle $Entry.Name) "Android/$($Entry.Name)" ([IO.Compression.CompressionLevel]::NoCompression)
    }
    if ($SameTreeAndroid) { Add-ZipFile $Zip $BundleManifest 'Android/android-companion.json' }
    Add-ZipFile $Zip $BuildFile 'buildnumber.txt'
    Add-ZipFile $Zip $ManifestPath 'release-manifest.json'
    foreach ($Path in @('README_FIRST.txt','LICENSE.txt','THIRD_PARTY_NOTICES.txt')) { Add-ZipFile $Zip (Join-Path $Root $Path) $Path }
} finally { $Zip.Dispose() }
$Zip = [IO.Compression.ZipFile]::Open($ItchPath, 'Create')
try {
    foreach ($Path in $Runtime) { Add-ZipFile $Zip (Runtime-File $Path) $Path }
    foreach ($Path in $Paths) { Add-ZipFile $Zip (Source-File $Path) "Source/$Path" }
    foreach ($Path in @('README_FIRST.txt','LICENSE.txt','THIRD_PARTY_NOTICES.txt')) { Add-ZipFile $Zip (Join-Path $Root $Path) $Path }
    Add-ZipFile $Zip $BuildFile 'buildnumber.txt'
    Add-ZipFile $Zip $ManifestPath 'release-manifest.json'
    Add-ZipFile $Zip $SourceManifestPath 'Source/source-manifest.json'
} finally { $Zip.Dispose() }

function Verify-ZipEntry($Archive, [string]$Name, [string]$Hash) {
    $Entry = $Archive.GetEntry($Name)
    if (!$Entry) { throw "Missing archive entry $Name" }
    $Stream = $Entry.Open()
    try {
        if ((Get-FileHash -InputStream $Stream -Algorithm SHA256).Hash -ne $Hash) { throw "Archive integrity failed: $Name" }
    } finally { $Stream.Dispose() }
}
Write-Host 'Verifying the ZIP entries against the manifests...'
$Zip = [IO.Compression.ZipFile]::OpenRead($ItchPath)
try {
    Verify-ZipEntry $Zip 'buildnumber.txt' (File-Hash $BuildFile)
    if ($Zip.Entries.Count -ne $Paths.Count + $Runtime.Count + 6) { throw "Unexpected itch archive entries." }
    foreach ($File in $Sources) { Verify-ZipEntry $Zip "Source/$($File.Path)" $File.Sha256 }
    foreach ($Path in $Runtime) { Verify-ZipEntry $Zip $Path $RuntimeHashes[$Path] }
} finally { $Zip.Dispose() }
$Zip = [IO.Compression.ZipFile]::OpenRead($SetupPath)
try {
    Verify-ZipEntry $Zip 'buildnumber.txt' (File-Hash $BuildFile)
    if ($Zip.Entries.Count -ne (7 + $AndroidLock.Files.Count + [int]$SameTreeAndroid)) { throw "Unexpected setup archive entries." }
    foreach ($Entry in $AndroidLock.Files) { Verify-ZipEntry $Zip "Android/$($Entry.Name)" $Entry.Sha256 }
    if ($SameTreeAndroid) { Verify-ZipEntry $Zip 'Android/android-companion.json' (File-Hash $BundleManifest) }
    Verify-ZipEntry $Zip 'data/lite-payload.zip' (File-Hash $PayloadPath)
    Verify-ZipEntry $Zip 'DeathHandLite-Setup.exe' (File-Hash (Join-Path $Stage 'DeathHandLite-Setup.exe'))
} finally { $Zip.Dispose() }
if ($TestInstaller) {
    & (Join-Path $PSScriptRoot 'Test-LiteSetup.ps1') -Stage $Stage -SetupZip $SetupPath -RuntimeHashes $RuntimeHashes -SourceFiles $Sources -Unified:$Unified
}
Get-FileHash -Algorithm SHA256 -LiteralPath $SetupPath,$ItchPath
