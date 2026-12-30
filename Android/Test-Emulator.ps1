param(
    [Parameter(Mandatory)][string]$SdkRoot,
    [Parameter(Mandatory)][string]$JdkRoot,
    [Parameter(Mandatory)][string]$Apk,
    [Parameter(Mandatory)][string]$StageDirectory,
    [string]$EmulatorPath,
    [string]$CareerCheck,
    [string]$PreviousApk,
    [switch]$MenuSectionsOnly,
    [switch]$EffectsOnly,
    [switch]$HealingOnly,
    [switch]$MapArtOnly,
    [switch]$OpticsOnly,
    [switch]$WallBuyActivityOnly,
    [switch]$SaveTransferOnly,
    [switch]$FinalActionOnly,
    [switch]$FinishMatches
)

$ErrorActionPreference = 'Stop'
$sdk = (Resolve-Path -LiteralPath $SdkRoot).ProviderPath
$jdk = (Resolve-Path -LiteralPath $JdkRoot).ProviderPath
$apkPath = (Resolve-Path -LiteralPath $Apk).ProviderPath
if (!$EmulatorPath) { $EmulatorPath = Join-Path $sdk 'emulator/emulator.exe' }
$emu = (Resolve-Path -LiteralPath $EmulatorPath).ProviderPath
$adb = Join-Path $sdk 'platform-tools/adb.exe'
$manager = Join-Path $sdk 'cmdline-tools/latest/bin/avdmanager.bat'
$serial = 'emulator-5574'
$app = 'com.melodiumhouse.deathhandlite'
if (((& $adb devices) -match "^$serial\s") -or
    (Get-NetTCPConnection -LocalPort 5574,5575 -State Listen -ErrorAction SilentlyContinue)) {
    throw 'Requested emulator ports are in use.'
}
if (Test-Path -LiteralPath $StageDirectory) { throw 'Use a new stage for the emulator.' }
$stage = (New-Item -Path $StageDirectory -ItemType Directory).FullName
$envKeys = @('TEMP','TMP','JAVA_HOME','ANDROID_HOME','ANDROID_SDK_ROOT','ANDROID_USER_HOME','ANDROID_AVD_HOME')
$before = @{}
foreach ($key in $envKeys) { $before[$key]=[Environment]::GetEnvironmentVariable($key,'Process') }
$guest = $null
function Adb([string[]]$argv) {
    & $adb -s $serial @argv
    if ($LASTEXITCODE -ne 0) { throw "ADB failed: $($argv[0])" }
}
function InstallGuestApk([string]$path,[switch]$Update) {
    $file=(Resolve-Path -LiteralPath $path).ProviderPath
    $argsForGuest=@('install','--no-incremental','--no-streaming')
    if($Update){$argsForGuest+='-r'}
    & $adb -s $serial @argsForGuest $file
    if($LASTEXITCODE -ne 0){
        & $adb -s $serial shell df -h /data | Out-File (Join-Path $stage 'install-data-space.txt')
        & $adb -s $serial logcat -d -t 400 -s PackageManager PackageInstaller installd AndroidRuntime | Out-File (Join-Path $stage 'install-log.txt')
        throw "Guest package install failed: $([IO.Path]::GetFileName($file)); see install-data-space.txt and install-log.txt."
    }
}
function Snap([string]$name) {
    Adb @('shell','screencap','-p','/data/local/tmp/lite.png') | Out-Null
    Adb @('pull','/data/local/tmp/lite.png',(Join-Path $stage "$name.png")) | Out-Null
}
function CheckFinishedMatches([string]$name){
    $result=Adb @('shell','am','instrument','-w','-e','finishMatches','yes','com.melodiumhouse.deathhandlite.qa/com.melodiumhouse.deathhandlite.EffectsCheck')
    $result | Set-Content -LiteralPath (Join-Path $stage "$name.txt")
    if(!($result -match 'INSTRUMENTATION_CODE: -1')){throw "Actual two-seat match finish failed: $result"}
    $result
}
function Tap([int]$x,[int]$y) { Adb @('shell','input','tap',"$x","$y") | Out-Null }
function Dump([string]$name) {
    Adb @('shell','uiautomator','dump','/data/local/tmp/lite.xml') | Out-Null
    $path=Join-Path $stage "$name.xml"
    Adb @('pull','/data/local/tmp/lite.xml',$path) | Out-Null
    [xml](Get-Content -LiteralPath $path -Raw)
}
function Choose([string]$text,[switch]$Optional) {
    for($i=0;$i -lt 5;$i++){
        $tree=Dump 'ui'
        # A match can finish between the last gameplay frame and the pause key.
        # Accept reaching Play only when its distinctive controls are actually present.
        if($text -eq 'Main menu' -and $tree.SelectNodes('//node[@text="Horde Survival"]').Count -and
            $tree.SelectNodes('//node[@text="Competitive Zombies"]').Count -and
            $tree.SelectNodes('//node[@text="Achievements"]').Count){return}
        if($text -eq 'Main menu' -and $tree.SelectNodes('//node[@text="Previous player"]').Count){
            Choose 'Continue'
            return
        }
        $node=$tree.SelectNodes('//node') | Where-Object { $_.GetAttribute('text').StartsWith($text,[StringComparison]::OrdinalIgnoreCase) } | Sort-Object { $_.GetAttribute('clickable') -eq 'true' } -Descending | Select-Object -First 1
        if($node -or $Optional){break}
        Adb @('shell','input','swipe','255','600','255','200','300') | Out-Null
    }
    if(!$node) {
        if($Optional) { return }
        throw "Cannot find '$text' in menu."
    }
    $bounds=$node.GetAttribute('bounds')
    if($bounds -notmatch '\[(\d+),(\d+)\]\[(\d+),(\d+)\]'){throw "Cannot read button bounds for $text"}
    Tap (([int]$Matches[1]+[int]$Matches[3])/2) (([int]$Matches[2]+[int]$Matches[4])/2)
}
try {
    $env:TEMP=$env:TMP=$stage
    $env:JAVA_HOME=$jdk
    $env:ANDROID_HOME=$env:ANDROID_SDK_ROOT=$sdk
    $env:ANDROID_USER_HOME=$stage
    $env:ANDROID_AVD_HOME=(New-Item -Path (Join-Path $stage 'avd') -ItemType Directory).FullName
    'no' | & $manager create avd --name LiteMobileSmoke --package 'system-images;android-31;default;x86_64' --device pixel_4
    if ($LASTEXITCODE -ne 0) { throw 'AVD creation failed.' }
    $emuArgs = @('-avd','LiteMobileSmoke','-port','5574','-no-window','-no-snapshot','-no-audio',
        '-no-boot-anim','-gpu','swiftshader','-partition-size','1536')
    $guestArgs = @{FilePath=$emu;ArgumentList=$emuArgs;WindowStyle='Hidden';PassThru=$true;
        RedirectStandardOutput=(Join-Path $stage 'emulator.out');RedirectStandardError=(Join-Path $stage 'emulator.err')}
    $guest=Start-Process @guestArgs
    $deadline=(Get-Date).AddSeconds(160)
    do {
        if($guest.HasExited){throw "Emulator has exited; see $stage"}
        $boot=& $adb -s $serial shell getprop sys.boot_completed 2>$null
        if($LASTEXITCODE -eq 0 -and $boot -eq '1'){break}
        Start-Sleep -Seconds 2
    } while((Get-Date) -lt $deadline)
    if($boot -ne '1'){throw 'Emulator boot timed out.'}
    Adb @('shell','wm','size','1280x720')
    Adb @('shell','wm','density','160')
    Adb @('shell','svc','wifi','disable')
    # Some AVDs use a Wi-Fi-only image; others bring telephony up after sys.boot_completed.
    Adb @('shell','cmd','connectivity','airplane-mode','enable')
    if(!((Adb @('shell','settings','get','global','airplane_mode_on')) -match '^1$')){throw 'Guest is not in airplane mode.'}
    function CheckWallBuyActivity([string]$label){
        $instrumentation='com.melodiumhouse.deathhandlite.qa/com.melodiumhouse.deathhandlite.WallBuyActivityCheck'
        $result=Adb @('shell','am','instrument','-w',$instrumentation)
        $result | Set-Content -LiteralPath (Join-Path $stage "wall-buy-$label.txt")
        if(!($result -match 'INSTRUMENTATION_CODE: -1')){throw "Live wall buy failed: $result"}
        Adb @('pull',"/sdcard/Android/data/$app/files/lite-wallbuy-activity.png",(Join-Path $stage "wall-buy-$label.png")) | Out-Null
        $result
    }
    if($FinalActionOnly){
        if(!$CareerCheck){throw 'Missing match history instrumentation.'}
        if($PreviousApk){
            InstallGuestApk $PreviousApk
            InstallGuestApk $apkPath -Update
        }else{InstallGuestApk $apkPath}
        InstallGuestApk $CareerCheck
        $result=Adb @('shell','am','instrument','-w','-e','history','yes','com.melodiumhouse.deathhandlite.qa/com.melodiumhouse.deathhandlite.WallBuyActivityCheck')
        $result | Set-Content -LiteralPath (Join-Path $stage 'final-action.txt')
        if(!($result -match 'INSTRUMENTATION_CODE: -1')){throw "Match history regression: $result"}
        $result
        return
    }
    if($SaveTransferOnly){
        if(!$CareerCheck){throw 'Missing save transfer instrumentation.'}
        InstallGuestApk $apkPath
        InstallGuestApk $CareerCheck
        $result=Adb @('shell','am','instrument','-w','-e','saveTransfer','yes','com.melodiumhouse.deathhandlite.qa/com.melodiumhouse.deathhandlite.CareerCheck')
        $result | Set-Content -LiteralPath (Join-Path $stage 'save-transfer.txt')
        if(!($result -match 'INSTRUMENTATION_CODE: -1')){throw "Save transfer regression: $result"}
        $result
        return
    }
    if($WallBuyActivityOnly){
        if(!$CareerCheck){throw 'Missing live wall-buy instrumentation.'}
        if($PreviousApk){
            InstallGuestApk $PreviousApk
            InstallGuestApk $CareerCheck
            try{CheckWallBuyActivity 'previous'}catch{Write-Warning $_.Exception.Message}
            InstallGuestApk $apkPath -Update
        }else{
            InstallGuestApk $apkPath
            InstallGuestApk $CareerCheck
        }
        $careerResult=Adb @('shell','am','instrument','-w','-e','saveTransfer','yes','com.melodiumhouse.deathhandlite.qa/com.melodiumhouse.deathhandlite.CareerCheck')
        $careerResult | Set-Content -LiteralPath (Join-Path $stage 'save-transfer.txt')
        if(!($careerResult -match 'INSTRUMENTATION_CODE: -1')){throw "Save transfer regression: $careerResult"}
        $careerResult
        $art=Adb @('shell','am','instrument','-w','-e','mapArt','yes','com.melodiumhouse.deathhandlite.qa/com.melodiumhouse.deathhandlite.EffectsCheck')
        $art | Set-Content -LiteralPath (Join-Path $stage 'map-art-check.txt')
        if(!($art -match 'INSTRUMENTATION_CODE: -1')){throw "Map art regression: $art"}
        $art
        CheckWallBuyActivity 'candidate'
        return
    }
    if($PreviousApk){
        InstallGuestApk $PreviousApk
        Adb @('shell','am','start','-W','-n',"$app/.MainActivity")
        Adb @('shell','am','force-stop',$app)
        if($FinishMatches -and $CareerCheck){
            InstallGuestApk $CareerCheck
            CheckFinishedMatches 'previous-played-finishes'
        }
        InstallGuestApk $apkPath -Update
    }else{InstallGuestApk $apkPath}
    if($OpticsOnly){
        if(!$CareerCheck){throw 'Missing test instrumentation.'}
        InstallGuestApk $CareerCheck
        $result=Adb @('shell','am','instrument','-w','-e','optics','yes','com.melodiumhouse.deathhandlite.qa/com.melodiumhouse.deathhandlite.EffectsCheck')
        $result | Set-Content -LiteralPath (Join-Path $stage 'optic-check.txt')
        if(!($result -match 'INSTRUMENTATION_CODE: -1')){throw "Optic regression: $result"}
        Adb @('pull',"/sdcard/Android/data/$app/files/lite-effects-qa",(Join-Path $stage 'captures')) | Out-Null
        $result;return
    }
    if($MapArtOnly){
        if(!$CareerCheck){throw 'Missing map art instrumentation.'}
        InstallGuestApk $CareerCheck
        $art=Adb @('shell','am','instrument','-w','-e','mapArt','yes','com.melodiumhouse.deathhandlite.qa/com.melodiumhouse.deathhandlite.EffectsCheck')
        $art | Set-Content -LiteralPath (Join-Path $stage 'map-art-check.txt')
        if(!($art -match 'INSTRUMENTATION_CODE: -1')){throw "Map art regression: $art"}
        Adb @('pull',"/sdcard/Android/data/$app/files/lite-effects-qa",(Join-Path $stage 'captures')) | Out-Null
        $art;return
    }
    if($HealingOnly){
        if(!$CareerCheck){throw 'Missing healing instrumentation.'}
        InstallGuestApk $CareerCheck
        $healing=Adb @('shell','am','instrument','-w','-e','heal','yes','com.melodiumhouse.deathhandlite.qa/com.melodiumhouse.deathhandlite.EffectsCheck')
        $healing | Set-Content -LiteralPath (Join-Path $stage 'healing-check.txt')
        if(!($healing -match 'INSTRUMENTATION_CODE: -1')){throw "Healing regression: $healing"}
        foreach($layout in 'solo','split'){foreach($i in 0..3){
            $name="colditz-heal-$layout-$i.png"
            Adb @('pull',"/sdcard/Android/data/$app/files/lite-effects-qa/$name",(Join-Path $stage $name))|Out-Null
        }}
        $healing;return
    }
    if($FinishMatches){
        if(!$CareerCheck){throw 'Missing emulator instrumentation.'}
        if(!$PreviousApk){InstallGuestApk $CareerCheck}
        CheckFinishedMatches 'played-finishes'
        if(!$EffectsOnly){return}
    }
    if($EffectsOnly){
        if(!$CareerCheck){throw 'A matching QA instrumentation APK is required.'}
        if(!$FinishMatches){InstallGuestApk $CareerCheck}
        $effects=Adb @('shell','am','instrument','-w','com.melodiumhouse.deathhandlite.qa/com.melodiumhouse.deathhandlite.EffectsCheck')
        $effects | Set-Content -LiteralPath (Join-Path $stage 'effects-check.txt')
        if(!($effects -match 'INSTRUMENTATION_CODE: -1')){throw "Effects pixel comparison failed: $effects"}
        foreach($mapName in 'bunker','colditz'){foreach($feature in 'corpse','blast','impact','fall'){foreach($state in 'on','off'){
            $name="$mapName-$feature-$state.png"
            Adb @('pull',"/sdcard/Android/data/$app/files/lite-effects-qa/$name",(Join-Path $stage $name))|Out-Null
        }}}
        foreach($mapName in 'bunker','colditz'){foreach($state in 'transition','settled'){
            $name="$mapName-sight-$state.png"
            Adb @('pull',"/sdcard/Android/data/$app/files/lite-effects-qa/$name",(Join-Path $stage $name))|Out-Null
        }}
        $effects;return
    }
    if($CareerCheck){
        InstallGuestApk $CareerCheck
        # MainActivity creates the default operator on first launch, not during installation.
        # Keep CareerCheck's non-fresh database guard; never seed over an existing career.
        if(!$PreviousApk){
            Adb @('shell','am','start','-W','-n',"$app/.MainActivity") | Out-Null
            Adb @('shell','am','force-stop',$app)
        }
        $checks=Adb @('shell','am','instrument','-w','-e','menuFixture','fresh','com.melodiumhouse.deathhandlite.qa/com.melodiumhouse.deathhandlite.CareerCheck')
        $checks | Set-Content -LiteralPath (Join-Path $stage 'career-check.txt')
        if(!($checks -match 'career=PASS') -or !($checks -match 'INSTRUMENTATION_CODE: -1')){throw "Career checks failed: $checks"}
    }
    Adb @('shell','am','start','-W','-n',"$app/.MainActivity")
    Start-Sleep -Seconds 3
    Choose 'GOT IT' -Optional
    Start-Sleep -Milliseconds 500
    if($MenuSectionsOnly){
        . (Join-Path $PSScriptRoot 'tests/Test-TwoPads.ps1')
        Test-TwoPads -MenuSectionsOnly
        $errors=Adb @('logcat','-d','-v','brief','AndroidRuntime:E','DeathHandLite:E','*:S')
        if($errors -match 'FATAL EXCEPTION|Could not initialize'){throw 'App crash during menu checks'}
        Write-Host "All six sections, both seat summaries, operator selection and Controls/Back passed: $stage"
        return
    }
    Snap '01-main'
    Adb @('shell','input','keyboard','keyevent','122','47') # Home, S
    if(!(Dump 'keyboard-wasd').SelectNodes('//node[@class="android.widget.Button" and @focused="true" and @text="Split Screen"]').Count){throw 'Keyboard S failed to move focus by one row'}
    Adb @('shell','input','keyboard','keyevent','51','51') # W twice, clamp at first row
    if(!(Dump 'keyboard-first').SelectNodes('//node[@focused="true" and @text="Horde Survival"]').Count){throw 'Keyboard W failed to stay on the first row'}
    Adb @('shell','input','keyboard','keyevent','123')
    if(!(Dump 'keyboard-last').SelectNodes('//node[@focused="true" and starts-with(@text,"Exit")]').Count){throw 'End key failed'}
    Adb @('shell','input','keyboard','keyevent','92') # Page up
    if((Dump 'keyboard-page').SelectNodes('//node[@focused="true" and starts-with(@text,"Exit")]').Count){throw 'Page up did not move'}
    Adb @('shell','input','keyboard','keyevent','122','62') # Home, Space -> Horde Survival
    if(!(Dump 'keyboard-open-match').SelectNodes('//node[@text="Start solo"]').Count){throw 'Space did not enter selected mode'}
    Adb @('shell','input','keyboard','keyevent','111')
    Adb @('shell','input','keyboard','keyevent','33') # E, next section
    if(!(Dump 'keyboard-split').SelectNodes('//node[@text="PLAYER 2"]').Count){throw 'Keyboard E did not reach split setup'}
    Adb @('shell','input','keyboard','keyevent','45') # Q, previous section
    Adb @('shell','input','keyboard','keyevent','53') # Y, controls
    if(!(Dump 'keyboard-controls').SelectNodes('//node[starts-with(@text,"Vertical sensitivity")]').Count){throw 'Keyboard Y did not reach controls'}
    Adb @('shell','input','keyboard','keyevent','111')
    if(!(Dump 'keyboard-return').SelectNodes('//node[@text="Achievements"]').Count){throw 'Keyboard Escape did not restore Play'}
    Adb @('shell','input','keyboard','keyevent','131') # F1
    if(!(Dump 'keyboard-status').SelectNodes('//node[@text="Status"]').Count){throw 'Keyboard F1 did not reach Status'}
    Adb @('shell','input','keyevent','4')
    Choose 'Settings'
    Choose 'World resolution'
    Choose 'World resolution'
    Choose 'Controller layout'
    Choose 'Vertical sensitivity'
    Snap '01-controller-layout'
    Adb @('shell','input','keyevent','4')
    Adb @('shell','input','keyevent','4')
    Choose 'Horde Survival'
    Choose 'Create a class'
    Choose 'Edit Class 1'
    Snap '01-class'
    Choose 'Perk 1'
    Choose 'Quick Hands'
    Choose 'Back'
    Choose 'Edit Class 1'
    if(!(Dump 'discarded-class').SelectNodes('//node[starts-with(@text,"Perk 1") and contains(@text,"None")]').Count){throw 'Back equipped a discarded class draft.'}
    Choose 'Perk 1'
    Choose 'Quick Hands'
    Choose 'Save & Equip Class'
    if(!(Dump 'saved-class').SelectNodes('//node[@text="Active Class 1"]').Count){throw 'Class did not equip.'}
    Choose 'Equip default loadout'
    Adb @('shell','input','keyevent','4')
    Adb @('shell','input','keyevent','4')
    Choose 'Mining farm'
    Snap '01-farm'
    Choose 'Card shop'
    Snap '01-card-shop'
    Adb @('shell','input','keyevent','4')
    Adb @('shell','input','keyevent','4')
    Choose 'Horde Survival'
    Choose 'Start solo'
    Start-Sleep -Seconds 6
    Snap '02-bunker-spawn'
    Adb @('shell','input','keyevent','135')
    Start-Sleep -Milliseconds 450
    Snap '02b-bunker-shoulder'
    Adb @('shell','input','keyevent','135')
    Adb @('shell','input','keyevent','62')
    Tap 1165 410
    Start-Sleep -Seconds 1
    Snap '03-bunker-fired'
    Adb @('shell','input touchscreen swipe 1040 540 1040 540 1200 >/dev/null 2>&1 & sleep 0.6; screencap -p /data/local/tmp/lite.png')
    Adb @('pull','/data/local/tmp/lite.png',(Join-Path $stage '04-bunker-ads.png')) | Out-Null
    Adb @('shell','input','keyevent','46')
    Start-Sleep -Seconds 2
    Snap '05-bunker-reloaded'
    Adb @('shell','input','keyevent','111')
    Start-Sleep -Milliseconds 500
    Choose 'Main menu'
    Choose 'Horde Survival'
    Choose 'Map'
    Choose 'Start solo'
    Start-Sleep -Seconds 8
    Snap '06-colditz-spawn'
    Tap 486 569
    Start-Sleep -Milliseconds 450
    Snap '06b-colditz-touch-shoulder'
    Tap 486 569
    Tap 1165 411
    Start-Sleep -Seconds 1
    Snap '07-colditz-fired'
    Tap 1177 561
    Start-Sleep -Seconds 2
    Snap '07b-colditz-reloaded'
    Adb @('shell','input','keyevent','3')
    Start-Sleep -Milliseconds 700
    Adb @('shell','am','start','-W','-n',"$app/.MainActivity")
    Start-Sleep -Seconds 1
    Snap '08-colditz-resumed'
    Adb @('shell','input','keyevent','111')
    Choose 'Main menu'
    Choose 'Deathmatch'
    Choose 'Bot Setup'
    Choose 'Deathmatch Bots'
    Choose 'Back'
    Choose 'Start solo'
    Start-Sleep -Seconds 5
    Snap '09-colditz-deathmatch'
    Adb @('shell','input','keyevent','111')
    Choose 'Main menu'
    Choose 'Deathmatch'
    Choose 'Map'
    Choose 'Start solo'
    Start-Sleep -Seconds 4
    Snap '10-bunker-deathmatch'
    . (Join-Path $PSScriptRoot 'tests/Test-TwoPads.ps1')
    Test-TwoPads
    $logs=Adb @('logcat','-d','-v','brief','AndroidRuntime:E','DeathHandLite:V','*:S')
    $logs | Set-Content -LiteralPath (Join-Path $stage 'app.log')
    if($logs -match 'FATAL EXCEPTION|Could not initialize|OpenGL texture upload failed') { throw "App error; see $stage/app.log." }
    foreach($entry in 'bunker mode=0 seats=1','colditz mode=0 seats=1','colditz mode=2 seats=1','bunker mode=2 seats=1','bunker mode=2 seats=2','colditz mode=1 seats=2'){
        if(-not($logs -match [regex]::Escape("Map ready: $entry"))){throw "Missing rendered scene: $entry"}
    }
    if(-not($logs -match 'World buffer: 960x540 scale=75')){throw 'Reduced 3D surface not verified.'}
    if($CareerCheck){
        $awardCheck=Adb @('shell','am','instrument','-w','-e','menuFixture','results','com.melodiumhouse.deathhandlite.qa/com.melodiumhouse.deathhandlite.CareerCheck')
        $awardCheck | Set-Content -LiteralPath (Join-Path $stage 'result-menu-check.txt')
        if(!($awardCheck -match 'career=PASS awards') -or !($awardCheck -match 'INSTRUMENTATION_CODE: -1')){throw "Result menu checks failed: $awardCheck"}
    }
    Adb @('shell','dumpsys','package',$app) | Where-Object { $_ -match 'version(Name|Code)|primaryCpuAbi' }
    Get-FileHash -LiteralPath $apkPath
    Write-Host "Inspect screenshots and input results in $stage."
} finally {
    if($null -ne $guest -and !$guest.HasExited) {
        & $adb -s $serial emu kill 2>$null | Out-Null
        if(!$guest.WaitForExit(10000)){$guest.Kill();$guest.WaitForExit()}
    }
    foreach($key in $envKeys){[Environment]::SetEnvironmentVariable($key,$before[$key],'Process')}
}
