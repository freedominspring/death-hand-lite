# Android career rollback test

This is an emulator-only test, not an APK, sign-off, or a phone migration.
Use an isolated API 31 x86_64 LiteNativeAudit AVD with its own disposable
data and ADB server on 5074, emulator port 5574. Run on a healthy D: scratch
directory. Never use a real career or a physical device.

Use the preserved dev72 build tree (dex/classes.dex and
lib/x86_64/libdeath_hand_lite.so). The runner checks both against the
qualified SHA-256 values. For the new revision, use the x86_64 native library
from the same working tree as the new Java code and a JDK 17 classes jar
as produced by Android/Build.ps1. Keep test classes out of the app.

From a scratch folder, using PowerShell 7.4 and SDK 36, set $repo to
the source root, $sdk, $jdk, $old, $library and $classes to those paths.

```powershell
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$api = "$sdk/platforms/android-36/android.jar"
$d8 = "$sdk/build-tools/36.0.0/lib/d8.jar"
$test = "$repo/Android/tests/rollback"
& "$jdk/bin/javac.exe" -source 17 -target 17 -classpath "$api;$classes" -d probe "$test/CareerRollback.java"
& "$jdk/bin/jar.exe" --create --file probe.jar -C probe .
& "$jdk/bin/java.exe" -cp $d8 com.android.tools.r8.D8 --lib $api --classpath $classes --min-api 26 --output qa.zip probe.jar
& "$jdk/bin/java.exe" -cp $d8 com.android.tools.r8.D8 --lib $api --min-api 26 --release --output current.zip $classes
& "$test/Test-CareerRollback.ps1" -Adb "$sdk/platform-tools/adb.exe" -OldStage $old -Library $library -Stage $PWD
```

The runner creates a new test-only guest directory, checks transfers, then
starts three separate Android VMs against the same scratch SQLite file:

1. Old code creates a two-seat and bot match, PIN, UTC shots, weapon mastery,
   a miner and an equipped card. It exports all profiles.
2. New code reads the database, tests full restore, selective owner remapping
   and duplicate import refusal. It finishes one more match twice to check
   idempotency, pays two more blocks and exports a second file.
3. Old code reopens the updated database and restores the new export.

Success requires three PASS lines. Inputs are synthetic. SQLite and the
production codecs are real; preferences use an in-memory test adapter.
Installed app lifecycle, actual document picker and power interruption
recovery remain separate tests.

### Map and wheel check

Add `-GameData <directory>` pointing to the exported game data root to
compare the original weapon and skin ordering on every map with the
current Android JNI composer. This checks real scene/rule decoding,
both inventories and HUD ammo in 26 seat/mode combinations. It also checks
a three-way scoreboard with two players and a bot: tied kills, the points
sort and final bonuses must not reorder the underlying owners. It does not
render, play a match, install an app, or verify physical input.

### Windows to Android and back

Use the disposable fixture root printed by RustShell/Test-ProfileRoundTrip.ps1
as $fixture. Add `-Portable $fixture` to the command above. The fourth
phase runs current production code under app_process, verifies the two
document intents and Downloads URI (not picker UI), opens windows.dhlsave,
and tests full and selective restore into separate databases. It checks
the lifetime and weekly counts after adding another match and exports the
result. Generate the fixture with the same source revision: the current
check requires recorded XP and damage for both seats in runDetails and
explicit default split quality and diagnostics for both owners. The partial
restore moves the first owner to slot two without overwriting the resident
player's preferences. For the full restore the Android fixture changes the
two owners' display settings separately before returning the file.
It checks selected-owner remapping, absent stats, and that opening the
old database does not invent details. Run from the source checkout with
the returned **test** file only:

```powershell
$env:DHLITE_GUEST_RETURN = '<absolute path printed after Android export hash>'
cargo test --manifest-path RustShell/Cargo.toml --locked --offline --features unified --bin death-hand-lite-shell -- android_sqlite_round_trip --ignored --nocapture
```

Require two passing tests: both the career return and the display-owner
return. Check the Windows reload and subsequent export (Nova: performance,
diagnostics on; Ray: full resolution, diagnostics off). The normal
desktop suite skips these cases when the guest has not been run. Do not use
an old guest result with a different fixture. Use app_process, not a plain
dalvikvm process: SQLite and document APIs need framework JNI registration.
