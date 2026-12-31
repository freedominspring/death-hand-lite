# Death Hand Lite: developer handoff

**Start here when changing gameplay, rendering, input or saves.** Reproduce the old failure first. Pick the relevant checks below, add a case that fails without your fix, then exercise the other seat and the other platform. A host test cannot see a bad Android texture upload; a screenshot cannot prove who paid for a gun.

[Baseline](#baseline) | [Code map](#code-map) | [Run checks](#run-checks) | [Regression cases](#regression-cases) | [Next device pass](#next-device-pass) | [Release and rollback](#release-and-rollback)

## Baseline

This handoff covers the [December 30 preview](https://github.com/freedominspring/death-hand-lite/releases/tag/v0.1.39%2B20261230T021239Z), public source [8d4ef1f](https://github.com/freedominspring/death-hand-lite/commit/8d4ef1fd5a94ad38440b203ded29d3bff0c0dffe). It is an offline game. Multiplayer here means local players and bots, not a network server.

- Windows `0.1.39+20261230T021239Z`: the unified Rust host is the playable version. Use **Standalone Rust candidate** in [BUILD.md](BUILD.md). The historical two-process launcher is not the regression target.
- Android `0.1.39-dev79+20261230T021239Z`: package `com.melodiumhouse.deathhandlite`, code 79. Original release APK SHA-256: `69f649391a6e147c43c92bf723f1c31f7ceae28321afbbfd33946d0457d06819`. Do not use a comparison rebuild as the original.
- The public history starts at a sanitized snapshot. Older hashes, workstation paths, private test drivers and rollback tags in historical notes may not exist in this clone. Treat [patch notes](PATCH_NOTES.md) as dated changes, not proof of a pass. [NEXT_UPDATE.md](NEXT_UPDATE.md) describes an older queue, not today's remaining tests.
- The next priority is the [isolated Android pass](#next-device-pass), then real two-pad play. No outstanding reload defect was reproduced in the two starting weapons. Do not rebalance them to compensate for the reserve count.

## Code map

| Change | Start here | Check the boundary |
| --- | --- | --- |
| Gameplay, weapons, bots | [arena.rs](RustShell/src/arena.rs), [crew.rs](RustShell/src/arena/crew.rs), [simulation.rs](RustShell/src/simulation.rs) | Keep costs, hit tests, timers and combat in the shared simulation. The host supplies inputs, not a second damage or purchase rule. |
| Teams, objectives, results | [team_deployment.rs](RustShell/src/team_deployment.rs), [search.rs](RustShell/src/search.rs), [hardpoint.rs](RustShell/src/hardpoint.rs), [match_report.rs](RustShell/src/match_report.rs) | Separate human seat, actor index, avatar, watched subject and persistent owner. These are not interchangeable. |
| Scene, assets, graphics | [data exporter](RustShell/Export-GameData.ps1), [content.rs](RustShell/src/content.rs), [geometry.rs](RustShell/src/geometry.rs), [world_renderer.rs](RustShell/src/world_renderer.rs) | Authored inputs live under `Client/content` and `Client/assets`. The C# exporter is still required. Fix the generator or source, never only generated files. Desktop GL 3.3 and GLES 3 share renderer code. |
| Windows shell | [main.rs](RustShell/src/main.rs), [unified.rs](RustShell/src/unified.rs), [lobby](RustShell/src/unified/lobby.rs), [input](RustShell/src/unified/input.rs), [HUD](RustShell/src/unified/hud.rs) | Build with `--features unified`. Check the packaged standalone, not just the source-tree executable. |
| Android shell | [MainActivity.java](Android/src/com/melodiumhouse/deathhandlite/MainActivity.java), [bridge.c](Android/native/bridge.c), [mobile.rs](Android/native/mobile.rs) | Java owns menus, device lifecycle, touch, HUD and platform services. When changing a native status field, update both writers and readers, including observed HUD, array sizes and both seats. |
| Persistence | [Windows transfer](RustShell/src/unified/transfer.rs), [journal](RustShell/src/unified/journal.rs), [Android careers](Android/src/com/melodiumhouse/deathhandlite/Careers.java), [Android transfer](Android/src/com/melodiumhouse/deathhandlite/SaveTransfer.java) | Check [portable and legacy save semantics](SAVE_TRANSFER.md) before changing IDs, slot order, settings, event formats or import defaults. |

## Run checks

Use a clean full clone on Windows x64, PowerShell 7.4+, Rust 1.99.0 MSVC, C++ Build Tools and .NET Framework 4.8. Use a **new PowerShell session** from the repo root. The example puts generated files in a new directory under your temp drive; set `$scratch` to another unused directory on a drive with room if needed. Never point a fixture at an installed game or personal profile directory.

### 1. Export and run targeted regressions

```powershell
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$scratch = Join-Path $env:TEMP ("lite-check-" + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $scratch
$env:TEMP = $env:TMP = $scratch
$env:CARGO_TARGET_DIR = Join-Path $scratch 'target'
$env:CARGO_BUILD_JOBS = '1'
$manifest = 'RustShell/Cargo.toml'
cargo fetch --locked --manifest-path $manifest
./RustShell/Export-GameData.ps1 -StageDirectory "$scratch/export"
$env:DHLITE_MOBILE_DATA = "$scratch/export/data"
$opts = @('--locked','--offline','--features','unified','--manifest-path',$manifest)
cargo test @opts --lib --bin death-hand-lite-shell -- --test-threads=1
cargo test @opts --test unified_match -- --ignored --test-threads=1
$checks = @(
    'mp_audit_modes_seats_scores_and_endings'
    'bots_horde_starts_at_story_spawn_and_produces_hostiles'
    'wall_buy_prompt_and_charge_follow_each_seats_view'
    'interrupted_wall_hold_never_spends_points_after_turning_back'
    'crew_wall_ammo_is_not_another_weapon_purchase'
    'surviving_crew_can_finish_a_wave_without_human_revives'
    'zombie_spectators_cycle_without_borrowing_rewards_or_input'
    'bot_helicopter_journal_matches_score_and_feed'
    'sprint_and_fire_cancel_reload_without_moving_uncommitted_rounds'
)
foreach ($case in $checks) {
    cargo test @opts --lib $case -- --include-ignored --test-threads=1
}
```

The export is also used by Windows despite the variable name. Use a fresh export after any asset change. The first fetch needs a network or a populated cache; see [offline restore](RustShell/Restore-CrateSources.ps1) for packaged sources. Confirm **each filter ran its named test**. Cargo can succeed with zero matches. [unified_match](RustShell/tests/unified_match.rs) has four data-dependent tests at this revision. Do not run every ignored test indiscriminately: some need old saves, a disposable guest, real audio or a separate fixture.

### 2. Check actual Windows pixels and navigation

Continue in the same session, in a graphics-capable Windows desktop session. The script creates separate evidence directories and prints their paths.

```powershell
cargo build @opts --bin death-hand-lite-shell
$exe = Join-Path $env:CARGO_TARGET_DIR 'debug/death-hand-lite-shell.exe'
foreach ($scene in 'Lobby','Bunker','Colditz') {
    ./RustShell/Test-UnifiedHost.ps1 -Executable $exe -Case $scene
}
```

Inspect `run.log`, the relevant BMPs and match `actions.tsv`. [Test-UnifiedHost.ps1](RustShell/Test-UnifiedHost.ps1) is the assertion list. Lobby tests an entire route, not just a title screen. Bunker uses two seats; Colditz uses one. The installed package needs its own checks. A short GPU-fenced diagnostic is not a sustained frame-rate measurement.

### 3. Exercise rematches after changing careers, bots or match end

Optional, longer, in the same session. The sentinel below is **only for the new empty directory** created by this block. Do not mark an existing profile tree disposable.

```powershell
$env:DHLITE_PROFILE_FIXTURE = (New-Item -ItemType Directory -Path (
    Join-Path $scratch ([guid]::NewGuid().ToString('N')))).FullName
[IO.File]::WriteAllText("$env:DHLITE_PROFILE_FIXTURE/DISPOSABLE", 'Lite.Profile.Test.1')
cargo test @opts --bin death-hand-lite-shell windows_endurance_rematches_reopen_and_restore -- --ignored --test-threads=1 --nocapture
```

[The fixture](RustShell/src/unified/endurance.rs) rotates owners and reopens records. It expects four competitive finishes and caps the two survival sessions at 90 simulated seconds each. Check the actual lineup: human game counts are **4, 0, 5** for this fixture. A player sitting out must not earn progress. Do not convert a time cap into a win or weaken an assertion to fit the wrong owner.

## Regression cases

Use these as acceptance criteria. If a rule intentionally changes, update its test and the rationale together. For a bug report include the map, mode, seat, input device, action sequence, expected result and smallest failing seed or capture. Never post real profiles or unredacted logs.

### Rendering and menus

| Previous failure | How to catch it |
| --- | --- |
| One player looked like several people. | In [actor_check.rs](RustShell/src/actor_check.rs), compare the actual GPU draw against **one** cell. Rotate the roster so the first bot is not avatar zero. Check both seats, near/far, all eight facings, idle, reload, melee, throw and a missing pose. Keep UV samples inside texel centers. At this baseline the fallback is one 130 x 275 standing figure, not a crop across an irregular sheet. Check `operator_strip` and `actor_frame` before changing draw counts. Lobby expects 16 comparisons. |
| Walls appeared to slide or darken while walking. | Walk straight and strafe in split Bunker and solo Colditz. Compare the same landmark from three positions, including the indoor/outdoor boundary. [wall_check.rs](RustShell/src/unified/wall_check.rs) compares rendered pixels with the wall atlas and geometry. A nonblack screen is insufficient. Preserve perspective normalization; do not compensate with global brightness. See [the original diagnosis](UNIFIED_ENGINE.md). |
| Green rectangles, wrong floor sprites or missing cover. | Take damage in Colditz and heal away from attackers. The world must remain visible through all four stages, with genuine green detail preserved on the amulet. Check Thompson ADS, corpses and dropped guns after a kill in Hardpoint. No hands on floor loot. Walk up to Bunker's central ammo box and solid props: art, collision and interaction must agree. Compare alpha after export, not just file names. [Healing history](Android/QA_DEV33.md) and [EffectsCheck](Android/tests/EffectsCheck.java). |
| A mode opened a new window or swallowed the first click. | In Lobby, check `lobby match results lobby lobby` with one window/context identity. Return to Standings and click without moving the pointer. Manually repeat in fullscreen and a moved window, tab away and back, then exit normally. No second visible window, changed display placement, stuck input or exit error. |
| A map showed the wrong preview or changed before confirmation. | [Scene layout](RustShell/src/minimap.rs) drives radar and preview, not a landmark image. Test nine competitive maps and the two survival maps. Browse to the end, Back, then confirm a different choice. Only confirmation may change the active map. Check the actual bitmap and loaded scene, not just the text. See `minimaps_match_every_original_tile` and [MatchStartupCheck](Android/tests/MatchStartupCheck.java). |

### Controls, combat and audio

- **One press, one action.** Hold confirm through a submenu transition; it must not immediately dismiss the new menu. Pause must remain open after releasing Start. Repeat with a remap and lost focus. A held trigger must not fire on reconnect. Tap View for the map, hold it for standings (Windows threshold 0.28 s). Tap Swap to switch, hold to use the wheel. Closing the wheel must not change the other seat's weapon. See [input tests](RustShell/src/unified/input.rs), [wheel](RustShell/src/wheel.rs) and [Android controller checks](Android/CONTROLLER_ACCEPTANCE.md).
- **Prompt priority.** With low ammo and reserve, expect the current binding (default keyboard R or Xbox X). Test both seats with different bindings. An eligible interaction wins; do not offer Reload while reloading, sprinting, spectating or out of reserve. Check `reload_only_when_possible_and_low` and `prompts_follow_seat_binding_and_disconnect` in [prompts.rs](RustShell/src/unified/hud/prompts.rs).
- **Ammo conservation.** Compare clip plus reserve before and after one shot, then across the reload commit point. One ordinary shot spends one; reloading transfers only the missing rounds. Cancel before and after commit, pause mid-animation, then switch and return. No duplication or lost rounds. Holding touch Fire on a semi-auto repeats at the weapon cadence; it must not repeat menu presses. Check `finger_hold_respects_cadence_release_reload_and_swap`. Check the same gun and optic from hip through ADS, fire and reload, especially shotgun and Thompson. Sprint cancels ADS.
- **Wrong wall purchase.** Bunker: P1 at (4.36, 20.28) aims at the AK-47; P2 at (4.36, 20.75) aims at the shotgun. Both are in overlap range. Assert artwork, price, prompt, received weapon, buyer and exact debit together. Aim away mid-hold or lose focus: no accidental ammo order. Compare [wall-buy history](Android/QA_DEV36.md) with [WallBuyActivityCheck](Android/tests/WallBuyActivityCheck.java). Also check the Thompson from the reachable side of the wall.
- **Interrupted purchase.** Hold Use at an owned wall gun with an empty reserve. Start melee, a throw or Colditz healing, turn away, release Use and look back. Only a fresh tap should buy ammunition. Check the debit and verify the weapon purchase count stays unchanged for both humans and bots.
- **Android controls.** With a controller attached, adjust Look sensitivity both ways on Controls. In solo play, enable touch and tap MAP without hiding touch. In split play, press and release system Back to pause once. A canceled release or an unassigned controller must leave play running.
- **Audio goes silent after play.** Run repeated split fights, loud overlapping shots, pause/resume and a rematch. Verify new shots remain audible without a backlog. The [Windows voice tests](RustShell/src/unified/audio/playback.rs) exercise retry and recycling. A silent PCM probe, queued event or successful API call does not prove audible sound. Check [Android playback](Android/src/com/melodiumhouse/deathhandlite/GameSounds.java) separately.

### Rules, bots and spectators

| Scenario | Pass condition |
| --- | --- |
| Start Horde with bots after Team Deathmatch | Both survival maps use the story spawn with reachable allies and hostile waves. No team score or support streaks. Open several doors and sample later spawns beyond the start room. Check `bots_horde_starts_at_story_spawn_and_produces_hostiles` and `survival_entrances_follow_open_doors_and_both_seats`. |
| All humans down with bot revives off | Leave one hostile due to spawn on Bunker and Colditz. The crew can finish the wave and surviving allies see the humans return after intermission. |
| Wounded, trapped or broke ally | Bots must respect walls, range, ammunition, prices, power, cooldowns and inventory. Test a door, wall upgrade, mystery box and rescue interruption. No teleport or free refill. Only Colditz Zombies permits amulet healing; it spends energy and precludes firing while channeling. Start with the tests in `arena/crew.rs`. |
| Competitive scoring | Nine maps x four rules x solo/split = 72 **fixture combinations**, not 72 full playthroughs. Check team spawn and markers, no double kill credit, feed, score leader and frozen final standings. FFA targets 30; Team Deathmatch targets 100 or ten minutes. In Hardpoint the radar marker and floor color must follow control. |
| Search and Destroy | Retrieve the bomb, drop on carrier death, recover it, plant at either site, defend or defuse. Confirm only one owner, human pickup opportunity before allied bots, and round reset for both seats. Check `search_rounds_use_floor_sites_and_restore_both_seats`. Also run natural rounds: log first contact, plants, defuses and stalls, not just the winner. |
| Helicopter | Test an exposed enemy, ally and enemy indoors. Check aircraft placement, radar, damage, shoot-down and kill credit. Score, kill feed and journal must agree for bot and human owners. See `competitive_support_is_seat_owned_and_obeys_cover` and `bot_helicopter_journal_matches_score_and_feed`. |
| Down in Zombies or eliminated in Search | Cycle live teammates both ways, include a bot, then let the watched actor die. HUD, first-person gun, ammo, armor and radar follow the subject. Controls, saved stats and rewards stay with the original seat. Do not replace the ordinary respawn kill cam. Compare `observer`, `display_status`, Android `Status.view` and the real seat data used by `recordResults`. |

### Save safety

1. Use two disposable humans with distinct controls, slots, spending and XP. Include a bot. Fire, miss and reload as P2, pause for a visible time gap, then end or leave immediately after the final action. Reopen the career. Check timestamps against event time, not just elapsed simulation seconds. Confirm one event per action and no P1/P2 crossover.
2. Export one `.dhlsave`. Test selecting P2 alone and all profiles, then travel Windows to Android and back. Android full restore **replaces** local careers and the shared farm; Windows restores into a separate career. Selected imports must not grant the farm or another player's history. Compare weapon IDs, binding ownership, bot identity, results and timestamps, not only total XP.
3. Exercise cancellation, a truncated copy and an interrupted restore on isolated storage. Relaunch before trusting the result. No partial economy/preferences swap, silent truncation or replayed XP. Older records may legitimately lack new fields. Never synthesize past events. Keep a pre-upgrade export: older readers cannot necessarily open a new archive.
4. Test legacy Windows import on Windows first, then re-export for Android. Check [Test-ProfileRoundTrip.ps1](RustShell/Test-ProfileRoundTrip.ps1) for required legacy inputs, [CareerCheck](Android/tests/CareerCheck.java) and [the guest rollback procedure](Android/tests/rollback/README.md). If an old binary or fixture is missing, record the gap rather than substituting current data.
5. Earn the first GOLD payout on Windows and let a different profile refresh the market. After transfer to Android, only the miner owner should gain Miners Keepers. Open List or send an item and select a short miner ID such as `rig-1`.
6. On Windows, import a profile named PROFILE 3, set a PIN on the auto-named PROFILE 3-2 seat and restore only that seat from a native backup. Check the PIN and progress under the new PROFILE 1 label.

## Next device pass

**What the preview actually demonstrated (December 30, 2026):**

- Windows: the development suite reported 88 library and 151 executable tests passed with 12 filtered out, plus the separate operator-sheet check. The GL checks used simulated input. Installed and offline-rebuilt copies each passed the window and 16 actor comparisons. Those counts are historical, not a target for the shorter commands above.
- Android: the independent dev79 rebuild matched 811 non-signature entries. On one Galaxy S25 Ultra (Android 17, ARM64), the in-place update from dev73 matched the original signed APK by full installed hash. Testing used remote input on the real device, not hands-on touch or Bluetooth pads.
- Solo Horde: Bunker pistol `12/93 -> 11/93 -> 12/92`; Colditz Webley `6/42 -> 5/42 -> 6/41` with pause/resume. The amulet restored **78 to 99 HP** as energy fell **100 to 67** while moving away from damage. These are observations, not required balance constants. Home and return kept the same paused match. Main Menu returned to Play.
- All four rules and nine preview **labels** were reached. Back preserved the active selection. With zero pads the split-screen guard requested two controllers. This did **not** verify nine rendered bitmaps, live multiplayer or two controllers. No test match with bots was started on that phone: even a new human profile can advance shared bot careers.

**Open checks for the next paired candidate, in order:**

1. Follow [Android build instructions](Android/README.md) and [Build.ps1](Android/Build.ps1). Use JDK 17, SDK 36, Build Tools 36.0.0, NDK r30 and both Rust 1.99.0 target sysroots. Check the directory structure expected by the script. Build both arm64-v8a and x86_64. Regenerate JNI headers from the same Java compile and run [bridge verification](Android/Build-NativeBridge.ps1); signatures alone cannot catch an array offset bug.
2. **Disposable emulator only:** [build QA instrumentation](Android/tests/Build-CareerCheck.ps1) with the same test signer as the app. The QA script expects alias `lite-dev`. Use [Test-Emulator.ps1](Android/Test-Emulator.ps1) on a dedicated host with the API 31 default x86_64 image, free ports 5574/5575 and fresh staging. Do not retarget it to a phone. Focused runs such as `-HealingOnly`, `-WallBuyActivityOnly`, `-FinalActionOnly` and `-SaveTransferOnly` need the QA APK via `-CareerCheck`. Run each in its own stage. Check startup and actual chooser bitmaps, both Horde maps, wall buys, optics, healing, final action persistence and SQLite transfer. Use a clean test installation for shared bot progression.
3. **Multiplayer and spectating:** exercise real menu starts and natural results for all four rules. The emulator runner loads [Test-TwoPads.ps1](Android/tests/Test-TwoPads.ps1) for two virtual devices. Run the two-seat cases with independently routed inputs, reversed reconnect order, P2-only remaps, pause, and both observers cycling during Zombies and Search. Check a watched reload, death, revival and return. Distinguish a seeded results dialog from a finished match. If a historic external harness is unavailable, use a manual route and state what remains untested.
4. **Physical inputs:** test touch-only, a controller connected at launch, hotplug, manual Show/Hide Touch, resume while connected, and removal. Confirm manual re-show persists and disconnect restores touch. Then repeat with two actual pads. Check audible sound and sustained Colditz performance separately; record device, render scale, cap, elapsed play time and frame-time distribution. Do not infer another phone's performance from these results.

## Release and rollback

**Known tooling mismatch at 8d4ef1f:** the older [Python comparison helper](Android/tests/verify_candidate_rebuild.py) lists only `Branding/Android` and a subset of root documents; [the exporter](Android/Export-Source.ps1) also includes the rest of `Branding`, `Installer` and more documents. Do not strip the additional sources or blindly accept a file-list mismatch. Compare `git ls-tree -r` at the recorded revision using the exporter's reviewed paths against the ZIP and `ANDROID_SOURCE_FILES.json`. Account separately for that manifest and `ANDROID_SOURCE_REVISION.txt`. Reject duplicates, unexpected files, missing files and mismatched Git blobs, sizes or SHA-256 values. Keep APK comparison separate from source verification.

- **Before packaging:** commit the exact tested inputs. Match a single UTC creation stamp across `Client/VERSION.txt`, `Client/GameBranding.cs`, both `buildnumber.txt` files and Android manifest version/metadata. The branding label also reads `NativeServerClient.ProtocolVersion` in `Client/DeadSignalNative.cs`. Increment Android versionCode with the dev suffix; keep the package ID and authorized signing identity. Update Cargo version/lockfile, patch notes and notices where applicable. A documentation-only change does not reissue a game build.
- **Android first:** keep secrets outside the checkout. Use a separate disposable environment for an independently signed build. Export [matching Android source](Android/Export-Source.ps1), rebuild it separately, compare entries by path, size and SHA-256 and verify the original signature and full hash. Never repack or sign over the original. Compare shared data with [Test-GameData.ps1](RustShell/Test-GameData.ps1); its `-AndroidManifest` is the build's **manifest.json**, not AndroidManifest.xml.
- **Windows:** use [Build-LiteRelease.ps1](Installer/Build-LiteRelease.ps1) with `-Unified -TestInstaller`, a new output directory and `-AndroidBundle` pointing to the same-commit companion. Its `android-companion.json` must match the revision, Android version and both hashes (`DeathHandLite-Android-Candidate.apk`, `DeathHandLite-Android-Source.zip`). Do not reuse an older companion or edit hashes to silence a failure. Test the fully extracted setup, optional source, upgrade, second copy, repair, uninstall, offline rebuild and itch standalone. Check that saves and unrelated files survive. See [release checks](RELEASE_CHECKS.md).
- **Before publishing:** inspect staged paths, archive members, nested source and installer payloads, manifests, author metadata, examples, and logs for private data. Never publish keys, credentials, personal paths, save files, device identifiers or unreviewed history. Retain [license](LICENSE.txt) and [third-party notices](THIRD_PARTY_NOTICES.txt). Verify release assets against recorded SHA-256 values. An upload message alone is not verification.
- **If a regression ships:** keep the affected save and a known-good export separate. Reproduce in a disposable copy at the tagged baseline and at the failing revision. Preserve the tag and original downloads. Revert the offending change in a new commit or fix forward, then rerun the failing case and its adjacent cases. Never force an Android downgrade or clear data to resolve a signature mismatch. Do not point an old reader at the only copy of a newer career.

When adding a fix, leave the exact test name, a minimal reproduction, platform coverage and any remaining gaps in the pull request. Update this file when an assumption changes; keep evidence attached to the version that was actually tested.
