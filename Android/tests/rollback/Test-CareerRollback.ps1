#Requires -Version 7.4
# Use only the isolated LiteNativeAudit AVD. No phone transport, installation, or production data.
param(
    [Parameter(Mandatory)][string]$Adb,
    [Parameter(Mandatory)][string]$OldStage,
    [Parameter(Mandatory)][string]$Library,
    [Parameter(Mandatory)][string]$Stage,
    [string]$Portable,
    [string]$GameData
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$target = @('-P','5074','-s','emulator-5574')
if (@(& $Adb @target emu avd name)[0].Trim() -cne 'LiteNativeAudit' -or
    (& $Adb @target shell getprop ro.kernel.qemu).Trim() -ne '1' -or
    (& $Adb @target shell getprop ro.product.cpu.abi).Trim() -ne 'x86_64' -or
    (& $Adb @target shell getprop ro.build.version.sdk).Trim() -ne '31') {
    throw 'Expected dedicated API 31 LiteNativeAudit x86_64 emulator'
}
$oldDex = "$OldStage/dex/classes.dex"
$oldLib = "$OldStage/lib/x86_64/libdeath_hand_lite.so"
if ((Get-FileHash $oldDex).Hash -ne '9D2A132BF28FF33E2B1C6A242B9B75F6A2179343232637D767ADC2B93462CD06' -or
    (Get-FileHash $oldLib).Hash -ne '322437303A838798E361DF608A9845D4C0D89FDFF0EDCDF3363AFB52C8C23DC3') {
    throw 'Not the qualified dev72 Android reference'
}
$name = 'lite-rollback-' + (New-Guid)
$root = "/data/local/tmp/$name"
$log = Join-Path $Stage "$name.log"
& $Adb @target shell mkdir $root "$root/legacy" "$root/upgraded"
foreach ($pair in @(
    @($oldDex,'legacy/classes.dex'),
    @($oldLib,'legacy/libdeath_hand_lite.so'),
    @($Library,'upgraded/libdeath_hand_lite.so'),
    @("$Stage/current.zip",'upgraded/current.zip'),
    @("$Stage/qa.zip",'qa.zip')
)) {
    $to = "$root/$($pair[1])"
    & $Adb @target push $pair[0] $to
    $hash = (Get-FileHash -LiteralPath $pair[0]).Hash
    if ((& $Adb @target shell sha256sum $to).Split(' ')[0] -ne $hash) { throw "Guest mismatch $to" }
    "$to $hash" | Tee-Object -FilePath $log -Append
}
$steps = @('seed','upgrade','reopen')
if ($GameData) {
    foreach ($map in 'bunker','colditz','dry_dock','lantern_row','alpine_switch','ochre_court','midway','painted_steps','brass_arcade') {
        & $Adb @target shell mkdir "$root/$map"
        foreach ($member in 'rules.tsv','scene.dhs') {
            & $Adb @target push "$GameData/$map/$member" "$root/$map/$member"
            if ((& $Adb @target shell sha256sum "$root/$map/$member").Split(' ')[0] -ne (Get-FileHash "$GameData/$map/$member").Hash) { throw "Guest mismatch $map/$member" }
        }
    }
    & $Adb @target push "$GameData/armory.tsv" "$root/armory.tsv"
    if ((& $Adb @target shell sha256sum "$root/armory.tsv").Split(' ')[0] -ne (Get-FileHash "$GameData/armory.tsv").Hash) {throw 'Guest armory mismatch'}
    $steps+='banks'
}
if ($Portable) {
    $inputFile = Join-Path $Portable 'windows.dhlsave'
    $outputFile = Join-Path $Stage "$name-returned.dhlsave"
    & $Adb @target push $inputFile "$root/windows.dhlsave"
    $hash = (Get-FileHash -LiteralPath $inputFile).Hash
    if ((& $Adb @target shell sha256sum "$root/windows.dhlsave").Split(' ')[0] -ne $hash) { throw 'Windows upload mismatch' }
    "Windows export $hash" | Tee-Object -FilePath $log -Append
    $steps += 'portable'
}
foreach ($step in $steps) {
    $path,$dex = if ($step -in 'upgrade','portable','banks') { 'upgraded','current.zip' } else { 'legacy','classes.dex' }
    # SQLite and DocumentsContract require framework JNI registration. Plain
    # dalvikvm doesn't perform the AndroidRuntime startup that app_process does.
    $result = & $Adb @target shell "CLASSPATH=$root/qa.zip:$root/$path/$dex LD_LIBRARY_PATH=$root/$path app_process /system/bin com.melodiumhouse.deathhandlite.CareerRollback $root $step"
    $result | Tee-Object -FilePath $log -Append
    if (($result -join ' ') -notmatch "PASS $step ") { throw "Failed $step" }
}
if ($Portable) {
    & $Adb @target pull "$root/guest.dhlsave" $outputFile
    $hash = (Get-FileHash -LiteralPath $outputFile).Hash
    if ((& $Adb @target shell sha256sum "$root/guest.dhlsave").Split(' ')[0] -ne $hash) { throw 'Android download mismatch' }
    "Android export $hash $outputFile" | Tee-Object -FilePath $log -Append
}
"Evidence: $log"
