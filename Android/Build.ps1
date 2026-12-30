param(
    [Parameter(Mandatory)][string]$SdkRoot,
    [Parameter(Mandatory)][string]$JdkRoot,
    [Parameter(Mandatory)][string]$NdkRoot,
    [Parameter(Mandatory)][string]$RustTargetsDirectory,
    [Parameter(Mandatory)][string]$StageDirectory,
    [Parameter(Mandatory)][string]$Keystore,
    [string]$KeyAlias = 'lite-dev'
)

$ErrorActionPreference = 'Stop'
if (!(Test-Path -LiteralPath $Keystore -PathType Leaf) -or !$env:DHLITE_KEYSTORE_PASSWORD) {
    throw 'Provide the existing development keystore and DHLITE_KEYSTORE_PASSWORD through the environment.'
}
if ((rustc --version) -notmatch '^rustc 1\.99\.0 ') { throw 'Use Rust 1.99.0 MSVC.' }
if (Test-Path -LiteralPath $StageDirectory) { throw 'Use a new build stage to preserve previous artifacts.' }
$source = Split-Path -Parent $PSScriptRoot
$receipt = Join-Path $source 'ANDROID_SOURCE_REVISION.txt'
if (Test-Path -LiteralPath (Join-Path $source '.git')) {
    $revision = & git -C $source rev-parse HEAD
    if ($LASTEXITCODE) { throw 'Cannot resolve the source revision.' }
} elseif (Test-Path -LiteralPath $receipt) {
    $revision = Get-Content -LiteralPath $receipt -TotalCount 1
} else { throw 'Use a Git checkout or the matching exported source with its revision receipt.' }
if ($revision -notmatch '^[0-9a-f]{40}$') { throw 'Invalid source revision.' }
$stage = (New-Item -Path $StageDirectory -ItemType Directory).FullName
$targets = (Resolve-Path -LiteralPath $RustTargetsDirectory).ProviderPath
$sdk = (Resolve-Path -LiteralPath $SdkRoot).ProviderPath
$jdk = (Resolve-Path -LiteralPath $JdkRoot).ProviderPath
$llvm = Join-Path (Resolve-Path -LiteralPath $NdkRoot).ProviderPath 'toolchains/llvm/prebuilt/windows-x86_64/bin'
$tools = Join-Path $sdk 'build-tools/36.0.0'
$toolsApi = Join-Path $sdk 'platforms/android-36/android.jar'
$manifest = Join-Path $PSScriptRoot 'AndroidManifest.xml'
[xml]$xml = Get-Content -LiteralPath $manifest -Raw
$version = $xml.DocumentElement.GetAttribute('versionName','http://schemas.android.com/apk/res/android')
$package = $xml.DocumentElement.GetAttribute('package')
if ($version -cnotmatch '^([0-9.]+)-dev([0-9]+)\+([0-9]{8}T[0-9]{6}Z)$') { throw 'Expected a dated Android development release.' }
$baseVersion=$Matches[1];$dev=$Matches[2];$utc=$Matches[3]
$ns='http://schemas.android.com/apk/res/android'
$meta=$xml.SelectSingleNode('/manifest/application/meta-data')
$tagFile=Join-Path $PSScriptRoot 'buildnumber.txt'
if ($dev -ne $xml.DocumentElement.GetAttribute('versionCode',$ns) -or
    $meta.GetAttribute('name',$ns) -cne "$package.BUILD_UTC" -or $meta.GetAttribute('value',$ns) -cne $utc -or
    [IO.File]::ReadAllText($tagFile).Trim() -cne $version -or
    [IO.File]::ReadAllText((Join-Path $source 'Client/buildnumber.txt')).Trim() -cne "$baseVersion+$utc") {
    throw 'Mismatched Android version code, UTC creation time or Windows release.'
}
[void][DateTime]::ParseExact($utc,"yyyyMMdd'T'HHmmss'Z'",[CultureInfo]::InvariantCulture)
$envKeys = @('TEMP', 'TMP', 'JAVA_HOME')
$previous = @{}
foreach ($key in $envKeys) { $previous[$key] = [Environment]::GetEnvironmentVariable($key, 'Process') }
function Run($program, [string[]]$arguments) {
    & $program @arguments
    if ($LASTEXITCODE -ne 0) { throw "$program failed with exit code $LASTEXITCODE." }
}
try {
    $env:TEMP = $env:TMP = $stage
    $env:JAVA_HOME = $jdk
    & (Join-Path $source 'RustShell/Export-GameData.ps1') -StageDirectory $stage -Platform Android
    $assets = Join-Path $stage 'apk-assets'
    $resource = (New-Item -Path (Join-Path $stage 'res/drawable-nodpi') -ItemType Directory).FullName
    Copy-Item -LiteralPath (Join-Path $source 'Branding/Android/death_hand_lite_adaptive_foreground.png') -Destination (Join-Path $resource 'lite_icon.png')
    $resZip = Join-Path $stage 'resources.zip'
    Run (Join-Path $tools 'aapt2.exe') @('compile','--dir',(Join-Path $stage 'res'),'-o',$resZip)
    $base = Join-Path $stage 'base.apk'
    Run (Join-Path $tools 'aapt2.exe') @('link','-I',$toolsApi,'--manifest',$manifest,'-o',$base,$resZip)
    $classes = (New-Item -Path (Join-Path $stage 'classes') -ItemType Directory).FullName
    $headers = (New-Item -Path (Join-Path $stage 'jni') -ItemType Directory).FullName
    $buildInfo = Join-Path $stage 'BuildInfo.java'
    [IO.File]::WriteAllText($buildInfo, "package $package; final class BuildInfo { static final String VERSION = ""$version""; }")
    $javaSources = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src/com/melodiumhouse/deathhandlite') -Filter '*.java' | Sort-Object Name | ForEach-Object FullName)
    Run (Join-Path $jdk 'bin/javac.exe') (@('-encoding','UTF-8','-source','17','-target','17','-classpath',$toolsApi,
        '-h',$headers,'-d',$classes,$buildInfo)+$javaSources)
    $classZip = Join-Path $stage 'classes.jar'
    Run (Join-Path $jdk 'bin/jar.exe') @('--create','--file',$classZip,'-C',$classes,'.')
    $dex = (New-Item -Path (Join-Path $stage 'dex') -ItemType Directory).FullName
    Run (Join-Path $tools 'd8.bat') @('--lib',$toolsApi,'--min-api','26','--release','--output',$dex,$classZip)

    $baseLib = (New-Item -Path (Join-Path $stage 'lib') -ItemType Directory).FullName
    $normalize = "--remap-path-prefix=$source=/death-hand-lite"
    foreach ($arch in @(@('aarch64-linux-android','arm64-v8a'),@('x86_64-linux-android','x86_64'))) {
        $target,$abi = $arch
        $sysroot = Join-Path $targets "rust-std-1.99.0-$target/rust-std-$target"
        if (!(Test-Path -LiteralPath (Join-Path $sysroot "lib/rustlib/$target/lib"))) { throw "Missing Rust target libraries for $target." }
        $abiOutput = (New-Item -Path (Join-Path $baseLib $abi) -ItemType Directory).FullName
        $rlib = Join-Path $abiOutput 'libdeath_hand_lite_shell.rlib'
        Run 'rustc.exe' @((Join-Path $source 'RustShell/src/lib.rs'),'--crate-name','death_hand_lite_shell','--edition=2024',
            '--target',$target,'--sysroot',$sysroot,$normalize,'--crate-type','rlib','-C','opt-level=2','-C','panic=abort','-o',$rlib)
        $rust = Join-Path $abiOutput 'libdh_runtime.a'
        Run 'rustc.exe' @((Join-Path $PSScriptRoot 'native/mobile.rs'),'--edition=2024','--target',$target,'--sysroot',$sysroot,$normalize,
            '--crate-type','staticlib','--extern',"death_hand_lite_shell=$rlib",'-C','opt-level=2','-C','panic=abort','-o',$rust)
        $output = Join-Path $abiOutput 'libdeath_hand_lite.so'
        & (Join-Path $PSScriptRoot 'Build-NativeBridge.ps1') -Llvm $llvm -Target $target -Headers $headers -RustLibrary $rust -OutputLibrary $output
    }

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    # Update buffers each added asset until close. Stream the resource APK and
    # payload into a new archive so memory stays independent of the art budget.
    $resourceApk = $base
    $base = Join-Path $stage 'assembled.apk'
    $archive = [IO.Compression.ZipFile]::Open($base,[IO.Compression.ZipArchiveMode]::Create)
    $inner = @()
    try {
        $template = [IO.Compression.ZipFile]::OpenRead($resourceApk)
        try {
            foreach ($entry in $template.Entries) {
                $copy = $archive.CreateEntry($entry.FullName,[IO.Compression.CompressionLevel]::NoCompression)
                $reader = $entry.Open()
                $dest = $copy.Open()
                try { $reader.CopyTo($dest) } finally { $dest.Dispose(); $reader.Dispose() }
            }
        } finally { $template.Dispose() }
        $files = [ordered]@{'classes.dex'=(Join-Path $dex 'classes.dex')}
        foreach ($file in Get-ChildItem -LiteralPath $assets -Recurse -File | Sort-Object FullName) {
            $files['assets/'+([IO.Path]::GetRelativePath($assets,$file.FullName)).Replace('\','/')] = $file.FullName
        }
        foreach ($abi in 'arm64-v8a','x86_64') { $files["lib/$abi/libdeath_hand_lite.so"]=Join-Path $baseLib "$abi/libdeath_hand_lite.so" }
        foreach ($item in $files.GetEnumerator()) {
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$item.Value,$item.Key,[IO.Compression.CompressionLevel]::NoCompression) | Out-Null
            $inner += [ordered]@{path=$item.Key;bytes=(Get-Item -LiteralPath $item.Value).Length;sha256=(Get-FileHash -LiteralPath $item.Value).Hash}
        }
    } finally { $archive.Dispose() }
    $aligned = Join-Path $stage 'aligned.apk'
    $apk = Join-Path $stage "DeathHandLite-$version.apk"
    Run (Join-Path $tools 'zipalign.exe') @('-P','16','-f','4',$base,$aligned)
    Run (Join-Path $tools 'apksigner.bat') @('sign','--ks',$Keystore,'--ks-pass','env:DHLITE_KEYSTORE_PASSWORD',
        '--ks-key-alias',$KeyAlias,'--out',$apk,$aligned)
    $cert = & (Join-Path $tools 'apksigner.bat') verify --print-certs $apk
    if ($LASTEXITCODE -ne 0) { throw 'APK signature verification failed.' }
    $cert
    Run (Join-Path $tools 'zipalign.exe') @('-c','-P','16','4',$apk)
    $entries = [IO.Compression.ZipFile]::OpenRead($apk)
    try {
        $history = $entries.GetEntry('assets/PATCH_NOTES.md').Open()
        try {
            if ((Get-FileHash -InputStream $history).Hash -ne (Get-FileHash -LiteralPath (Join-Path $source 'PATCH_NOTES.md')).Hash) {
                throw 'The bundled patch history differs from the shared source.'
            }
        } finally { $history.Dispose() }
        # The exporter runs in a child scope. Resolve the originals here,
        # independently of the staged APK inputs we are verifying.
        $soundRoot = (Get-Item -LiteralPath (Join-Path $source 'Client/assets/sounds')).FullName
        $clips = @(Get-ChildItem -LiteralPath $soundRoot -File -Recurse | Where-Object { $_.Extension -in '.mp3','.wav','.ogg' })
        if (!$clips.Count -or @($entries.Entries | Where-Object FullName -Like 'assets/sound/*').Count -ne $clips.Count) {
            throw 'Android sound inventory differs from the authored game.'
        }
        foreach ($clip in $clips) {
            $key = 'assets/sound/'+[IO.Path]::GetRelativePath($soundRoot,$clip.FullName).Replace('\','/')
            $entry = $entries.GetEntry($key)
            if (!$entry) { throw "Missing Windows sound: $key" }
            $s=$entry.Open()
            try { if ((Get-FileHash -InputStream $s).Hash -ne (Get-FileHash -LiteralPath $clip.FullName).Hash) { throw "Changed Windows sound: $key" } }
            finally { $s.Dispose() }
        }
        foreach ($map in 'bunker','colditz') {
            $content=if($map -eq 'bunker'){'dead_signal_content.json'}else{'dead_signal_content_colditz.json'}
            $pc=(Get-Content -LiteralPath (Join-Path $source "Client/content/$content") -Raw | ConvertFrom-Json).zombieCategories
            $rr=[IO.StreamReader]::new($entries.GetEntry("assets/$map/rules.tsv").Open())
            try {$rows=@($rr.ReadToEnd() -split "\r?\n" | Where-Object { $_.StartsWith("enemy`t") })}finally{$rr.Dispose()}
            $rr=[IO.StreamReader]::new($entries.GetEntry("assets/$map/rules.tsv").Open())
            try {$rules=$rr.ReadToEnd() -split "\r?\n"}finally{$rr.Dispose()}
            if ($map -eq 'bunker') {
                # Check the actual signed data, not just the files in the export directory.
                $guns = @($rules | Where-Object { $_.StartsWith("weapon`t") })
                $shotgun = @($guns | Where-Object { $_.StartsWith("weapon`tbunker_shotgun`t") })
                if ($shotgun.Count -ne 1) { throw 'Expected one Bunker shotgun.' }
                $slot = [Array]::IndexOf($guns,$shotgun[0])
                $row = $shotgun[0].Split("`t")
                $pixels = @(624.5,456,178)
                foreach ($n in 0..2) {
                    $actual = [double]::Parse($row[24+$n],[Globalization.CultureInfo]::InvariantCulture)
                    if (!([math]::Abs($actual*1254 - $pixels[$n]) -lt 0.1)) { throw 'Shotgun optical calibration mismatch.' }
                }
                $lens = $entries.GetEntry("assets/bunker/optic-$slot.png").Open()
                try {
                    $original = Join-Path $source 'Client/assets/weapons/red_dot/bunker_shotgun_ads_ai.png'
                    if ((Get-FileHash -InputStream $lens).Hash -ne (Get-FileHash -LiteralPath $original).Hash) {
                        throw 'Android and Windows shotgun artwork differ.'
                    }
                } finally { $lens.Dispose() }
            }
            $authored=(Get-Content -LiteralPath (Join-Path $source "Client/content/$content") -Raw | ConvertFrom-Json)
            $panels=@($rules | Where-Object { $_.StartsWith("panelart`t") })
            $panelWeapons=@($authored.weapons.id)
            if($map -eq 'bunker'){$panelWeapons+='bunker_beacon70'}
            if($panels.Count -ne $panelWeapons.Count){throw "$map missing wall-buy bindings"}
            foreach($i in 0..($panelWeapons.Count-1)){
                $id=$panelWeapons[$i]
                $fields=$panels[$i] -split "`t"
                $validArt=if($id -eq 'bunker_beacon70'){$fields[3] -ceq 'beaconWallBuy'}else{[bool]$authored.assets.PSObject.Properties[$fields[3]]}
                if($fields.Count -ne 4 -or $fields[1] -cne $id -or $fields[2] -cne "panel-$id.png" -or !$validArt){
                    throw "$map wrong wall art binding for $id"
                }
                if(!$entries.GetEntry("assets/$map/$($fields[2])")){throw "$map missing wall art for $id"}
            }
            foreach($name in 'station-cases','perk-0','perk-1','power-off','power-on','trap-off','trap-on'){
                if(!$entries.GetEntry("assets/$map/$name.png")){throw "$map missing $name"}
            }
            if ($rows.Count -ne $pc.Count) {throw "$map enemy roster count differs"}
            for($i=0;$i -lt $pc.Count;$i++){
                if(($rows[$i] -split "`t")[1] -cne $pc[$i].key) {throw "$map enemy identity/order differs at $i"}
                $frames=@("enemy-$i.png","dir-$i.png")
                if($map -eq 'colditz'){$frames+="enemy-attack-$i.png"}
                foreach($frame in $frames){$entry=$entries.GetEntry("assets/$map/$frame");if(!$entry -or $entry.Length -le 100){throw "$map missing $frame"}}
            }
        }
        foreach($map in 'dry_dock','lantern_row','alpine_switch','ochre_court','midway','painted_steps','brass_arcade'){
            foreach($asset in 'scene.dhs','textureAtlas.png','rules.tsv','landmark.jpg'){
                if(!$entries.GetEntry("assets/$map/$asset")){throw "Missing $map/$asset"}
            }
        }
        foreach($phase in 0..5){if(!$entries.GetEntry("assets/bunker/beacon-$phase.png")){throw "Missing Beacon-70 pose $phase"}}
        foreach($sheet in 'smg','diesel','carbine','arcadeheavy','flash','hands','sighted'){
            if(!$entries.GetEntry("assets/armory/$sheet.png")){throw "Missing armory atlas $sheet"}
        }
        foreach ($file in $inner) {
            $entry = $entries.GetEntry($file.path)
            if (!$entry -or $entry.Length -ne $file.bytes) { throw "Missing APK input: $($file.path)" }
            $stream = $entry.Open()
            try { $hash = (Get-FileHash -InputStream $stream).Hash } finally { $stream.Dispose() }
            if ($hash -ne $file.sha256) { throw "APK input differs: $($file.path)" }
        }
    } finally { $entries.Dispose() }
    [ordered]@{version=$version;created_utc=$utc;id=$package;revision=$revision;apk=(Split-Path $apk -Leaf);apk_sha256=(Get-FileHash -LiteralPath $apk).Hash;
        files=$inner;signature=@($cert)} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $stage 'manifest.json') -Encoding utf8
    Get-Item -LiteralPath $apk | Select-Object FullName,Length
} finally {
    foreach ($key in $envKeys) { [Environment]::SetEnvironmentVariable($key,$previous[$key],'Process') }
}
