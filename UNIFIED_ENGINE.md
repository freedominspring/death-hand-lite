# Death Hand Lite | Unified engine development

## Lobby parity | 0.1.37+20261227T205747Z

The Windows lobby, Android activity and both radars use the authored
scene via Scene::minimap. Never substitute landmark.jpg for a map.
Windows caches only floor rectangles while browsing and applies the
existing kit recall path only on confirmation. Android keeps the exact
per-map radar bitmap and disables filtering for the menu drawable only.
Use the unified_match minimaps test with shipped data. The Lobby GL
fixture checks tile centers in the nine chooser frames (180 through 188).
Android MatchStartupCheck inspects the actual chooser bitmap identity,
scaling filter and active choice before proceeding to its match route.
Keep guest evidence distinct from host compilation and physical pad tests.

## Windows input audit | 0.1.36+20261227T163600Z

Reference: Client/DeadSignalNative.cs BeginMapScoreboardHold,
FinishMapScoreboardHold and NormalizeAimMode. Keep the 0.28 second
threshold and the explicit aim preference on each loaded profile.
Window events feed the next render sample; simulation then retains a
press until its first fixed tick. A focus reset must cancel unconsumed
input and pending ammo purchases without inventing a release. Empty
XInput slots are probed at most once per 250 ms during continuous play.

Run the locked unified Cargo library and executable tests with
--include-ignored windows_audit --test-threads=1 and DHLITE_MOBILE_DATA
pointing at disposable GameData. Check Lobby, Bunker and Colditz with
Test-UnifiedHost.ps1 separately. Use a disposable profile fixture for
career tests. Simulated pad input is not physical hotplug testing.

## Windows presentation regression | 0.1.35+20261227T081708Z

The conversion's original floor and HUD checks missed a world-space
interpolation failure. In a split Bunker view looking north from (25,18),
the front wall is at depth 5. A diagnostic pixel read gave shade 44/255
instead of 0.86, depth 1 instead of 5, and V 24/255 rather than about
0.48. A walk changed the portion of the texture visible. Preserve the
projected reference with the attributes and normalize together in the
desktop shader. Do not apply a second global exposure multiplier.

Run RustShell/Test-UnifiedHost.ps1 with -Case Bunker, Colditz and Lobby
separately as described below. The two survival tests compare actual GPU
color to ray intersections and the wall atlas at three positions (BMP
184 through 186). Never point the fixture at real profiles. The lobby
uses the controller command dispatcher; it does not verify physical pads.

Development check, RTX 4060 Laptop OpenGL, 960x564, disposable profiles:
split Bunker median channel error 4.9-6.2/255 and solo Colditz 3.4-3.9/255
across the sampled views. Lobby, two-seat Hardpoint and the save/restore
route passed. Default host run: 40 library and 108 executable tests
passed; 51 data-dependent or platform fixtures excluded. These results
are for the development executable, not package installation evidence.
The paired Android candidate keeps its own input, UI and shader path.
No save schema migration. Production and device evidence is separate.

## Paired qualification | 2026-12-27 UTC

Windows 0.1.34+20261227T051500Z and Android 0.1.34-dev74+20261227T051500Z
are private tests, not a public launch. Both tags (lite-windows-0.1.34 and
lite-android-0.1.34-dev74) point to 6aefd2d8dc0e94c0f1d06f443d483fc1b7a5b613.
The QA-only fixture correction below is subsequent, not a new game build.

- Exact delivery SHA-256: Setup BFC8030A146189DD1AB7F9D8F62FD5A79E98246B9D5AB528FCC8D2769A89DF33;
  itch 6E4874B0C78D1F1372798090422F80FD967C2F8E7FD21392CCA9948698A35DDD;
  APK 8DDAA47F690EA45482B061C6AAC67077AD1F67FFE44A6FF856002CEF4DEA7764;
  Android source 250E85B17A06DDE57A74C2213DD1146629648A39C778DD7B41EA19979903039F.
  Asset and source manifest hashes are in the signed-candidate release tag messages.
- Evidence in D:/LiteQA/Temp/flight74. Compare74.ps1
  and compare.log: 80/80 matched the preconversion Android simulation
  (19,200 ticks; 2,425 events). Excludes deliberate companion changes.
  Median/p95 simulation step after warmup, old 3.2/10.0 us, new 3.3/9.8 us.
  No apples-to-apples sustained Windows rendering speed claim.
- windows-release.log: 806 common assets checked against signed APK, all
  nine scenes. Setup and itch member verification, extracted integration,
  optional source, second installation, repair, uninstall, save preservation
  and offline rebuild passed. Installed RTX 4060 Laptop OpenGL 3.3, lobby,
  split Bunker and solo Colditz; medians 0.80 and 0.69 ms for gameplay
  diagnostics, both p95 1.00 ms across 120 GPU-fenced turns. Not full FPS.
- asset-checks and final-checks supplement the extracted-source suite:
  71 core, 123 host + two SQLite return cases, 3 mobile arena, 4 unified
  map/weapon/tile tests, 1 Windows geometry and 1 earlier Windows save.
  The SQLite return was generated in the earlier isolated private guest;
  see qualify-shared-20261227T0447Z/guest-check.log.
- Android-QA.md, guest74.log and startup74.log: 12 emulator feature cases
  and 17 startup checks, five split with virtual pads. The original startup
  fixture tried an advanced saved class at level one. Correctly rejected.
  The rerun used the exact same game with the test-only MatchStartupCheck
  now committed here, both rejection (-e locked yes) and unlocked cases.
  Rebuild-receipt records 810 matching non-signature entries.
- desktop-verified.json and verified-destinations.json: verified desktop
  launcher plus 809 members, independent local cloud storage readback for all
  nine items. The delivery console formatter returned an error AFTER the
  receipt and final readback. Independent rehash passed. No cloud claim.
- Original editions, prior Lite launcher and live saves left intact.
  Rollback tag death-hand-lite-pre-rust-0.1.32. Import instead of overwriting.
  Device tests pending. No physical controller, sustained
  thermal performance or universal parity assertion. See SAVE_TRANSFER.md.

## 2026-12-27 UTC | Paired private candidate

Windows 0.1.34+20261227T051500Z uses the standalone Rust host. Android
0.1.34-dev74+20261227T051500Z shares the engine, with Android activity,
surface, menus, system input, audio and SQLite integration in Java/JNI.
Earlier entries describe their own revisions, not the current test status.
Use BUILD.md for the current build commands. Retain the preconversion tag.

The reference test directory is Temp/rust-career-checks/sprites-1797875681897/
qualify-shared-20261227T0447Z outside the source tree. At a5fb809:

- all-shared.log 71/71 after fixing Colditz seed 417, two seats, one
  companion. core.log is the earlier failure. The 32-case survival sweep
  still enforces the same ten-second movement/action threshold.
- host-fixture/host.log 123/123 excluding Android returns; guest-return.log
  2/2 on the actual x86_64 Android SQLite export. guest-check.log includes
  legacy seed, upgrade, old-reader reopen, both restore paths and 26 bank
  seat checks across nine maps. 40 JNI declarations matched both ABIs.
- gl-Lobby.log, gl-Bunker.log and gl-Colditz.log passed. 120 measured
  diagnostic turns including GPU completion on Intel Arc, 960x564:
  split Bunker median/p95 1.45/8.49 ms; solo Colditz 1.20/8.56 ms.
  These are not sustained game performance or results from a phone.
- Later standalone --gpu-info probe returned Intel Arc and OpenGL 3.3.
  Production GPU preferences come from the Cargo build script. These
  checks do not replace release packaging or real input acceptance.

## Standalone host checkpoint, 2026-12-20 UTC (development only)

Build from this branch with `cargo build --manifest-path RustShell/Cargo.toml --locked --offline --features unified`.
This Windows build **excludes** the C# game host. The normal no-feature
release build, desktop shortcut and existing installs are unchanged.
No APK, installer, new release number, live save migration or public update
is implied. The preconversion rollback tag is `death-hand-lite-pre-rust-0.1.32`.
Last paired release: Windows `0.1.33+20261220T185933Z`, Android
`0.1.33-dev73+20261220T185933Z`. Do not replace either with a partial port.

### Standalone setup path (development only)

The existing dual-process packages remain the default. The new opt-in
`Installer/Build-LiteRelease.ps1 -Unified -TestInstaller -AndroidBundle <directory>`
requires the signed Android companion plus its matching source for the
same commit and UTC build stamp. Run in a clean checkout with the same
offline crate cache as the classic build and a JDK on PATH for save tests.
The installer is still Windows setup tooling, not part of the game engine.
The candidate compiles one Rust game executable, includes the icon, version,
and verified Client/GameData, and excludes the legacy game EXE on fresh
installs. Existing files from previous installs are not purged. RustProfiles
is not installer payload and must survive repair and uninstall. Use a
user-writable install directory. All project sources including the old
engine used by the asset compiler still go into the source payload.

For an isolated diagnostic, use PowerShell 7.4+:

```powershell
./Installer/Test-UnifiedLayout.ps1 -Executable <standalone-exe> -Data <exported-data> -AndroidApk <paired-apk> -Scratch <isolated-directory>
```

2026-12-21: tested this path in an unregistered, disposable install on D,
without shortcuts. Signed dev73 APK vs dated Windows export: 806 identical
files / 166,141,121 bytes, nine scenes and one different version label.
810 installed runtime hashes verified. The lobby resolved data beside the
EXE from another working directory. OpenGL lobby, two-seat Bunker and solo
Colditz checks passed; repair and uninstall both left the career sentinel
intact. Both installer policy self-tests passed. Evidence: Temp/rust-career-checks/
pkg-1797860824960/layout-fixture-01.log.
This fixture is not a distribution. Full paired source rebuild, signed
APK, production installer/itch ZIP and upgrade qualification remain open.

### Prepare game data without building an APK

Use PowerShell 7.4+ on Windows, a clean staging directory and the .NET
Framework compiler used by Client/build_local.ps1. For example:

```powershell
$stage = 'D:/isolated-test/new-windows-stage'
./RustShell/Export-GameData.ps1 -StageDirectory $stage
$env:DHLITE_MOBILE_DATA = Join-Path $stage 'data'
./RustShell/Test-GameData.ps1 -Data $env:DHLITE_MOBILE_DATA -AndroidManifest 'D:/isolated-test/paired-build/manifest.json'
```

The default Windows mode creates data/ with the Windows version label.
Android/Build.ps1 uses the same exporter with -Platform Android for apk-assets/.
The exporter/ directory is temporary compiler tooling, not runtime payload.
It includes a junction to the checkout's assets; never package or follow
that junction for cleanup. Retain the real build sources. The .NET compiler
is still used at build time for lossless authoring compatibility. No Java,
APK, Android signing material or Android SDK is needed to produce the
Windows tree. Use only a same-version reference manifest for comparison.
The comparison checks the label pairing, exact paths, lengths and SHA-256
of every other data file. It does not authenticate the reference or replace
the package and source checks for a release.

December 21 UTC development checks: PowerShell syntax, refusal of an
existing data directory, and a synthetic comparison of a pair plus rejection
of incorrect labels, different bytes of equal length, extra and missing
files passed. Local fixture under ../Temp/rust-career-checks/
checker-fixture-02. Nine existing independent
Windows .dhs files (713,747 bytes) in ../Temp/unified-preflight/walls matched
the Android flight73/build/manifest.json scene checksums. Subsequently a
fresh Windows export matched 806 files byte for byte (166,141,121 bytes)
including all nine scenes. The 807th, buildnumber.txt, carried the expected
platform-specific version. Local record: ../Temp/rust-career-checks/
windows-data-1797844712674/comparison.json, against flight73 manifest
BEF6FE036856DB966600F857B016946F068A54C06DFFB0B79EA612CFB9773F05.
The complete dev72 inventory is still present. Differences from dev72 are
version text, patch notes and Bunker's shotgun optic and sight coordinates.
These checks do not compare every original desktop-only interface asset.

### Run separately

Use a writable development folder on D and the complete same-revision
exported data (see Reproduce below). The example assumes the target, TEMP,
TMP and Cargo cache have already been set to development folders. For
an isolated Windows transfer, export from the original game first. Keep
the original export private. Skip the import command for a fresh roster.

```powershell
$exe = Join-Path $env:CARGO_TARGET_DIR 'debug/death-hand-lite-shell.exe'
& $exe --rust-import 'D:/isolated-test/export.dhlsave' 'D:/isolated-test/new-career'
& $exe --rust-play $env:DHLITE_MOBILE_DATA 'D:/isolated-test/new-career'
```

Double-click in a writable standalone test directory with the exported
assets in `data` beside the binary to use `RustProfiles` as the parent.
The explicit CLI is preferred. Never aim it at a production game directory.
The original career stays in `LiteRust-v1`. The library keeps each additional
import under a separate `careers/<UTC>/LiteRust-v1` in the same parent.
A transfer refuses an existing destination. A Windows transfer document has a 64 MiB development limit
and must have 1 to 1,000 human profiles. The unmodified full document is retained as
`base.dhlsave`, including legacy fields not yet used. Back up this whole
folder together, not just a single run or base file. Use the portable
export described below to move a career between platforms.

- Reads names, XP, kills, games, mastery, the eight Windows award IDs and
  optional PIN records. Deployment prompts separately for protected seats.
  PIN verification uses the same Windows PBKDF2 parameters and the original
  stored verifier. Profile protection is not encryption. No writeback to
  the original profile store.
- Per-owner classes are scoped by map and zombies vs multiplayer, keyed
  by weapon ID and validated against the selected profile at load. Settings
  are written via a synced temporary file and rename. The build has a
  selectable local roster, records, human-only filter, credits and history.
  Career scores include credited Windows records and new Rust runs. Human
  deaths include deaths in credited Windows runs. Named bot careers also read
  legacy XP, mastery, kills, deaths and finished runs. They have no wallets.
- Every started match uses a fresh private pending directory. No borrowed
  production histories. A successful exit syncs the action receipt, writes
  all owners' deltas and publishes the directory by rename. Unfinished
  pending folders don't award progress. A voluntary exit still records
  activity but not a completed-game placement reward. No background repair.
- The Rust host has keyboard/mouse solo and XInput routes, two-pad split,
  gamepad hold-to-select wheel, map, HUD, scoreboard, aim options and
  queued Windows sound cues. The simulation, renderer, unlocks, bot class
  selection rules, XP, payouts, standings and core market calculations
  are Rust. The Android activity, audio device, persistence and UI still
  use Java/JNI. The Windows release still uses its original C# frontend.

### Career transfers and rollback (development only)

The shipped C# and Android stores remain authoritative. Nothing in the Rust
preview opens a live profile location automatically. Use disposable stores in tests.
Keep the original export and the old installation. Returning to the old game
uses its existing saves, **not** the extra progress earned inside the preview.
The pre-Rust code remains tagged `death-hand-lite-pre-rust-0.1.32`; use
a separate checkout, not a reset or a downgrade over a live installation.

#### Use the lobby

On Windows, **Saves > Import earlier Windows profiles** reads the current
Windows user's earlier Lite profiles on request only. Close the original
game first. The reader takes a bounded snapshot of profile, PIN, award and
offline world files, omits the same private fields as the C# exporter,
checks the file inventory again, and opens the ordinary all/selected picker.
It never requests recovery or writes to the original location. The old
private signing files and raw private ledger are not transfer inputs.
An interrupted or invalid world blocks the copy. Where a world has never
been saved, only a fresh zero-balance world is created in the snapshot.

2026-12-21 check: 56/56 host tests, plus old Windows restart. Direct copy
matched the old engine's exported Profiles and World, including PIN and
farm. The second player's individual import excluded shared assets. The
test used a disposable substitute for LocalAppData and compared input
bytes after the copy, including damaged and interrupted cases. Evidence:
../Temp/rust-career-checks/earlier-1797861462951/
lite-rust-profile-fixture-03/host-results.log.

The current development target uses a single **portable .dhlsave** on
Windows and Android. Open **Saves** on Rust Windows or **Profiles** on
Android and choose **Export all profiles**. Use Downloads (the Android
picker also lets you choose a different folder). Copy that one file to
Downloads on the other device. Choose **Import a save** / **Import save**.
This is an offline snapshot, not automatic synchronization. Always export
the most recently played copy before switching devices. Keep saves private:
PINs are salted verifiers, but the file is not encrypted.

Windows also opens the original Windows JSON, legacy Android v1 JSON from
the original exporter and older Rust-only `.dhlrust` backups. Android
still opens old Android JSON. Use the new Windows host to re-export old
Windows files before moving to Android. Both ends must support the new
format; earlier installed releases do not understand portable archives.

- Choose all profiles and farm, or mark individual
  names and choose **Selected profiles only**. Confirmation defaults to
  Cancel. A Rust backup stays open read-only during selection. The preview
  checks its checksum before displaying callsigns and XP.
- On Android a full restore **replaces** the current SQLite career and
  preferences after confirmation. Export the old save first. Individual
  imports add selected people, reject duplicate names, remap IDs and keep
  the destination economy. On Windows imports always create a new career.
  Selecting people carries their farm activation and net score points, not
  shared GOLD or tradeable assets. No match is replayed for rewards.
- Switch career reopens a previous local career. The original is always
  listed first. An import does not merge with, roll back or delete it.
  Only the small `active-rust-career.txt` selection changes when switching
  after validation. Preserve the entire library parent if moving it by hand.
- The verification route uses a new fixture directory instead of real
  Downloads. No real user settings, saves or Downloads are used in the tests.

#### Portable save maintenance

Keep the wire format independent of the installed app version. The v1
envelope retains the Windows Rust archive header, member lengths and SHA-256
trailer. The final member, `portable.json`, is the Android v1 ordered table
snapshot. Android writes just this member, and skips native Windows members
while still verifying the whole archive. On Windows, prefer the original
native journal if present; never add its rewards to the portable snapshot.
Use `.dhlsave` so both file pickers can discover the transfer. New exports
always include the portable snapshot, regardless of extension. Older
Windows-only archives remain readable on Windows.

- Preserve table order, stable map, weapon, achievement and perk IDs, UTC
  milliseconds, integer GOLD units, PIN verifier parameters and per-owner
  keys. Add a migration reader and fixtures before changing these. Bump
  the schema for incompatible changes; never reinterpret an existing ID.
- The portable table payload is limited to 48 MiB; the Windows conversion
  base is limited to 64 MiB. No automatic deletion or truncation. Keep the
  original if a limit, malformed row, name conflict or unsupported roster
  blocks a transfer. Both ports support 1,000 human profiles and the eleven
  named Lite bots. Empty reserved Windows seats are not additional people.
- Both platforms retain match summaries, action timestamps including
  unmatched actions, XP, awards, mastery, class selections, equipped
  optics, characters, net points and full-restore economy. Controls that
  differ between platforms are not blindly remapped. Android touch and PC
  display/key settings can travel as per-owner preferences. Do not promise
  that all platform-only menus, statistics or historical fields are shown on
  the other platform. Keep the Windows original for exact native history.
- With JDK 17 on PATH, run `RustShell/Test-ProfileRoundTrip.ps1` against
  the disposable reference engine. It runs the Rust writer, Android Java
  reader/writer and the Rust import picker with damage and ownership cases.
  Supply `-AndroidJar <sdk>/platforms/android-36/android.jar` to include
  the two-way keyboard and controller exercise on the host.
  `node Android/tests/PortableSQLite.cjs <fixture-root>` also checks both Java
  files against Android's schema using Node 22.13+ SQLite in memory. These
  are host checks, not a substitute for the Android guest and picker tests.

#### Profiles and bot controls

- In Loadout choose a seat. On Profile, left/right quick-select; A, Enter
  or a click opens the list. Up/down browse and left/right page. New
  Profile adds a fresh wallet and operator, up to 1,000 people including
  imports. The other split-screen seat is marked In Use and unavailable.
  Callsign sets a display name (up
  to 18 letters, numbers, spaces, underscores and hyphens). Type directly
  or use the on-screen keyboard with a mouse or gamepad. The immutable
  original owner name still identifies that player's imported wallet.
- Access PIN allows each seat to set and confirm a 4 to 8 digit PIN
  or remove it by entering the current one. Protected classes require
  confirmation before editing. Leaving Loadout, switching profiles or
  seats, and losing focus clear the class unlock. The PIN verifies
  separately for deployment and the farm. It does not encrypt exports.
- A synced `operator-NNN.json` per edited profile retains the alias and
  either a salted verifier or an explicit PIN removal. It participates in
  Rust backup and restore. The base Windows export stays byte-identical,
  including any original PIN verifier. A malformed override stops the load.
- Bot Setup controls independent Zombies and multiplayer counts, bot
  skill, survival revives and collecting loot. A second seat temporarily
  limits multiplayer bots to ten. Earlier Rust preferences default both
  survival options to on and keep the active mode's prior count.
- Records: open a row with A, Enter or click. X toggles human filtering.
  The history view reads up to 50 recent summaries for that human or bot.
  Rust history resolves the actor from the saved results order, not today's
  assignments. Dates on Rust matches are the start time in UTC; on Windows
  imports they are the stored end time. Unknown statistics show a dash.
  The view limit does not truncate saved records or action logs.

#### Command line

Close the preview before using the commands. The CLI operates on an explicitly chosen,
writable offline folder, not a synchronized or network directory. Example:

```powershell
# Full transfer, including the shared world and accounts.
& $exe --rust-import 'D:/isolated-test/export.dhlsave' 'D:/isolated-test/new-career'
# OR transfer only selected Windows ProfileId values into a different fresh parent.
& $exe --rust-import-profiles 'D:/isolated-test/export.dhlsave' 'D:/isolated-test/chosen' rust_one rust_two
# Export all committed Rust progress in a single file, then restore on a fresh path.
& $exe --rust-export 'D:/isolated-test/new-career' 'D:/isolated-test/career.dhlsave'
& $exe --rust-restore 'D:/isolated-test/career.dhlsave' 'D:/isolated-test/restored'
```

- The CLI always addresses the exact parent of `LiteRust-v1`, not the last
  menu selection. Commands never replace an existing destination. Selective transfer follows
  Windows' separation of profile/run rewards from communal assets: no shared
  GOLD, serials, miners, listings, unselected profiles or bot careers. Use
  **full import** to keep those. No merge with an existing active roster.
- The native Windows portion contains the base if present, settings, committed
  results, timestamped action logs and trade records. Unknown committed files
  fail the export; incomplete staging files are excluded. The SHA-256 check
  detects damage, not authenticity. The private files are not encrypted.
  A failed read or write may leave a private staging path outside the active
  save. Retry to a fresh destination with the original file; don't rename a
  partial file to recover it. The preview does not restore an in-progress match.
- Class choices follow the owner, map and mode. All five slots and the selected
  slot, weapon IDs, perk IDs, and the two independent sight choices come from
  the offline Windows class book. The previous Rust preview's one-class key
  remains slot 1 and its enabled optic flag means all unlocked weapons. Level
  limits still apply. The first exported profile seeds shared volume.
  Each Windows operator seeds their own aim, sensitivity, acceleration and
  supported keyboard assignments. Unsupported Windows keys and duplicates
  use available defaults in the preview; the actual base is not rewritten.
  Older Rust preferences without owner controls retain their previous
  shared ADS and sensitivity as the default for each seat.
- Farm and market use the selected seat's own PIN. The class editor selects
  the player. Confirm a trade a second time to commit, or cancel it. Includes
  five miner tiers, crew activation, ten-minute catch-up, two finite pistol
  card runs, equip, listings, buying, gifts, GOLD transfers and a Rust trade
  list. The next payout redistributes pending fees and official sale proceeds.
  Listed rigs are inactive. Imported points are spendable, not cumulative XP.
  The old wallet must balance against issued GOLD, and active listings must
  resolve to a matching asset. A mismatch blocks full migration rather than
  silently discarding funds. Keep the original for investigation.
- Profile order is immutable for a career. Newly committed trades and runs
  reference those slots. Older previews keep their four human slots, then 11
  bots. Larger Windows exports reserve all human slots ahead of the bot IDs.
  One Windows process at a time holds the career lock.

### Lobby and transfer verification, 2026-12-21 UTC

Development only, following `6bf6515`. No version or released binary changed.
Use the scripts under Reproduce with isolated directories; never point a
verification command at user profiles. Local evidence below is relative to
`D:/LiteQA/Temp/rust-career-checks` and is not shipped.

- `round-tripsaves2.txt`: 21 desktop tests, one Windows integration
  test, the isolated C# reader and CLI transfer checks passed. This includes
  Windows full/individual import, duplicate name, retained original wallet
  order after a rename, PIN cancellation/mismatch, PIN rotation and backup,
  damaged selection, interrupted export recovery, simulated settings write
  failure, old bot defaults, swapped seats and an action log over 4 KiB.
  The C# reader accepted boundary fixtures at 1,192 and 1,194 XP.
  Its source export stayed unchanged, SHA-256
  `BA47755EC023F486DDB565AC1C0CE2E51E6B94DEBBD5D7D404ED92D52AC8BE08`.
- The first GPU check failed because the capture script attempted to
  create lobby frame 203 twice. Separate IDs 217 and 218 now preserve both
  post-restore screens without allowing file replacement. Rebuilt the debug
  host; all three graphics checks below ran on the same RTX 4060 Laptop GPU
  executable, SHA-256
  `330E0C960CD8DC6922509B28D20A9C2EAE865D8A42FE4C384739DA00AA20594F`.
- `lite-gpu-Lobby-dd12a958d67247f1bd3aeb5bfb278981`: scripted two-seat
  Hardpoint in Brass Arcade with ten bots, one shot per person then early
  exit, both profiles' individual shot histories, P2-only crew, callsign
  and PIN, protected kit, backup, cancel, restore, return to original.
  Compared all five files: preferences, edited identity, trade, actions
  and results. All matched. Fixture Downloads archive SHA-256
  `32F76BF3E50A6F8F19E5E164A3FA73479C266D30801BE69D98D2F77E166B828D`.
- `lite-gpu-Bunker-1228d98d9dd9484eae5939c16906fac7`: two shotgun
  seats, 8 poses, 18 transition ticks, 6 to 5 shells each, HUD and surface
  samples passed. `lite-gpu-Colditz-b82214e591784ac0b0a07c297c9d95cc`:
  solo Webley 6 to 5, HUD and journal passed. These are smoke tests,
  not full matches, frame-rate benchmarks, a real Downloads folder,
  physical controller, Android or hardware acceptance.

### Career checkpoint verification, 2026-12-20 UTC

- `RustShell/Test-ProfileRoundTrip.ps1` using the isolated flight73 test
  engine: 16 desktop unit/fixture tests passed plus the Windows profile
  integration test. The older C# reader reopened two separate profile
  copies at 1,192 XP (level 1, 13 kills) and 1,194 XP (level 2, 14 kills).
  Their shots came from simulation. Score and XP boundary gains in that
  test are controlled inputs, not a completed match.
- The C# producer created an additional economy document: six blocks,
  21 score points, one hand-crank rig, Red Pistol #1, 49.95 GOLD in
  the wallet and 250.05 pending. Full restore and the source file both
  hashed to `BAB9B94CCF68391D4C98CF449E032DAC4B3B7BA61CBD6CF0D41EAE0C38B27613`.
  Checked PIN, selected class 4 of 5 with the optic on the shotgun only,
  and Morgan Blake's separate bot career. Also tested a synthetic
  512-person document, torn backups, conflicts and duplicate transactions.
  The CLI checks in the script were run separately on that same fixture.
- Standalone debug binary SHA-256
  `16711BFED72CA249C02408D391D9CB0F7F7974EB83C06EFCA62FF47133061249`.
  `Test-UnifiedHost.ps1 -Case Lobby` ran on RTX 4060 Laptop GPU:
  two seats and ten bots in Brass Arcade Hardpoint. Each fired once
  (6 to 5), then left early. Verified distinct histories and retained
  settings, cancellation followed by P2-only crew activation, and an
  export and restore of the resulting preferences, one trade, actions
  and results. All four file hashes matched. Archive SHA-256
  `FC75EB4A3C3CAB22501FF0A1E1772A6F0078D783E9387429EFFFC4408F25F982`.
  These are scripted checks, not physical pads, a full round, a phone
  test, or release qualification. No live saves were used.

### Controls checkpoint, 2026-12-21 UTC

Loadout > Controls edits the selected operator's Look, Controller, Movement,
Combat and Gear pages. Use LB/RB, Page Up/Down, tabs, or the category row.
Select then press the new button/key, or cycle with the arrows. Conflicting
assignments exchange places. Apply keeps changes; returning or losing focus
discards the draft. Escape and fixed pad menu actions cannot be remapped.
Triggers and mouse buttons stay available. Physical keys are solo gameplay
only. The menu routes and the gameplay controls are independent.

Both hosts route positive-up stick aim, vertical scaling, inversion, ADS
slowdown and hold/toggle with actual sprint cancellation through aim.rs and
Simulation::player_input. The Android host flips the raw down-positive axis
once. The desktop no longer inverts raw stick-up and mouse-up. Android keeps
its own touch layout, gestures and platform key codes, with no store change.

Isolated evidence in Temp/rust-career-checks, not release binaries:

- round-tripInput2.txt: 24 desktop tests plus the legacy profile integration
  test, C# readback, full and selected legacy import, and refusal to overwrite.
  aim-all.txt: 57 library tests and five arena/match/geometry tests passed.
- lite-gpu-Lobby-569a9c0d774244aca1bffa77134fd08d: RTX 4060 scripted
  two-seat Hardpoint, ten bots, both receipts, P2 Y/A swap, I for forward,
  inversion, PIN, export, restore and return to the original career. Five
  restored members matched. Captures 219-223 show the five control pages.
  The first run assigned the next key row; the fix covers all 36 keys and 12
  pad actions. No physical pad claim.
- input-link-fixture-04: javac 17 app and
  instrumentation compiled, generated header checked by NDK 30 clang, API
  26 debug links export 28 methods each. ARM64 SHA-256
  ea1bc956d0d69d7a9027a602f66b76791944bab3b4c95e9fffc4ece3d33edbe1;
  x86-64 3824819d9a590c24964053b46fbf2c24ad6a0ce5069ec270dce034279c4ddf7e.
  These are not APKs. No installed Android runtime test on this revision.

### Selective Rust restores, 2026-12-21 UTC

The Windows picker previews both formats. Full backups still restore
unchanged; selected-only imports rebuild each retained match in original
seat order. Persistent owner numbers are remapped separately from seat
numbers. The selected owners keep PINs, aliases, classes, controls,
scores, mastery, awards and the original UTC timestamps and telemetry on
their own events. Other seats' events, bot records and shared assets do
not transfer. Text inside event details can still mention opponents.
The destination is a new career, never an edit to the current one.

When discarding the shared ledger, `points.json` carries the historical
score-point expenditure, crew flag and mining achievement for the chosen
owners. Subtracting that expenditure once from receipts avoids both
refunding a miner and charging for it twice after another export.
New full backups include that member when present. Earlier development
readers reject the new member rather than silently ignoring it. Use this
reader or newer for the resulting archive; keep the original export.
The index stores file offsets; only non-journal entries are read whole
(64 MiB max, 1 KiB for operator and trade entries). Match events stream
line by line, not as one in-memory career log.

### Store and transfer checks, 2026-12-21 UTC (not a release)

- Both stores use the same Rust price, supply and miner power tables.
  Android still owns SQLite transactions. Miner indices 0-4 and card
  indices 0-1 keep their prior meaning. The old GOLD and point units
  are unchanged. Four isolated economy tests passed including comparison
  against the prior tables. Android CareerCheck now checks those values
  through JNI too; it was compiled, not run on Android in this check.
- The Windows Rust lobby now previews both packaged cards in the store
  and uses the selected item and serial for inventory, gift and sale views.
  It loads each image only on first view, preserving the image proportions.
  The lobby uses its own GL context, not the match texture bank.
- Test-ProfileRoundTrip.ps1: 25 Windows host tests passed plus one legacy
  reader compatibility test. The P2-only fixture imported twice, preserved
  one shot including UTC, omitted P1 and bot history, and left 500 points
  from 3000 after a 2500-point purchase. A separate class/control test
  passed after extending it for a selected owner remapped to slot 0.
  Original Windows fixture unchanged. Log: ../Temp/rust-career-checks/round-tripSelect1.txt.
- Test-UnifiedHost.ps1 -Case Lobby: isolated RTX 4060 check used Rust
  with cached Cargo dependencies (no incremental debug database), two
  scripted seats and 10 bots on Brass Arcade Hardpoint. Checked both
  per-seat shots, five restored member hashes, owner controls and return
  to the original. Captures 224-226 show the picker and both store cards.
  No purchase, active phone, physical controllers or real user saves.
  Local evidence under ../Temp/rust-career-checks/catalog-check-dec21-1797819076325/lite-gpu-Lobby-73698f9b1a7a46cba608fe93e60d42ed/.
- Java app and instrumentation compiled against API 36. The header and C
  signatures checked, and both Android API 26 debug libraries linked with
  28 JNI exports. Local checks under ../Temp/rust-career-checks/input-link-fixture-05/.
  ARM64 SHA-256 11A095D95782FD9FB980380B6EABDDBB3E28F534C7407736BB1E8C814F369A28;
  x86_64 640F9F15993B909126F69FD39C3D36FF48787B826FC9473CCE80A401B6C71034.
  No APK or device result. Re-run the complete suites against the final
  combined source before any release.

### Additional profiles, 2026-12-21 UTC (development only)

- The Windows Rust host keeps original profile and 11 bot result IDs
  fixed from the immutable Windows import or four initial slots. Later
  player IDs follow the bots on disk; the list still shows humans first.
  Numeric operator files load before results. Single/group restores remap
  both results IDs and per-match seat numbers. Callsign changes cannot
  change ownership. No edits to Android databases or live saves.
- 27/27 Windows host tests passed with the disposable .NET fixture,
  including append, full restore, single and five-person selection with
  existing bot history, duplicate name refusal, capacity, paging and clicks.
  Test-UnifiedHost.ps1 -Case Lobby (RTX 4060, scripted inputs, 2 seats
  and 10 bots, Brass Arcade Hardpoint) created CD from the P2 grid, refused
  P1's occupied slot, reselected AB, exported, restored and reopened the
  original. Six restored file hashes matched. See captures 227/228 and
  run.log under ../Temp/rust-career-checks/profiles-1797820801560/lite-gpu-Lobby-13aecb13e58448bd896b9ea4e3a14bf2/.
  No physical controller, phone, installer or signed release qualification.

### Window and frame pacing, 2026-12-21 UTC (development only)

Display is above Quit in the Rust Windows lobby. The first seat owns the
single window; PIN-protected settings check P1. Fullscreen is desktop-sized
without a mode switch. Choose Windowed or Borderless Window, the monitor
and one of the Windows size presets that fit it. Choosing an explicit size
leaves fullscreen. Missing screens fall back to the primary; no desktop
resolution changes. VSync and 30/60/90/120/144/unlimited apply in matches,
not the menu. Driver overrides and actual hardware speed still apply.
The Windows export fields DisplayMode, DisplayResolution, DisplayDevice,
VSync and FpsCap are read per owner. Pre-display Rust settings use defaults.

- 29/29 isolated host tests including Windows fixtures, old preference
  files, monitor offsets, saved choices and selected-owner remapping.
- The initial Colditz hidden-window redraw check stalled relying on
  WM_PAINT. Retested the deadline-driven event loop on RTX 4060: 12 draws
  in 404.97 ms at cap 30 after resizing to 960x540. Not a gameplay FPS
  benchmark. Colditz solo fired 6 to 5; Bunker split both fired 6 to 5
  with reticle and surface detail probes passing. Lobby exercised Display
  for P1, six matching restored hashes, scoped settings and player creation.
  See ../Temp/rust-career-checks/pacing-1797821848760/lite-gpu-*/run.log
  and lobby capture 229. No physical monitor switching, controller or
  phone tests. Nonexclusive fullscreen, real focus changes and sustained
  timing still need hands-on verification.

### Shared player classes and operator selection, 2026-12-21 UTC

The Rust player resolver in classes.rs now checks stored class choices
on both hosts. It rejects a wrong weapon type, premature unlock, duplicate
perk, invalid perk or second perk before level 10 at deployment. It does
not edit the underlying class. Perk thresholds and the optic XP gate come
from Rust. The 17 armory additions are multiplayer choices or Zombies box
weapons, not Zombies starting class choices. Only original guns (without
the Beacon) count toward legacy level spacing, using Windows rounding:
original slot 2 opens at level 34 in Bunker and 26 in Colditz. Beacon stays
at level 45. These are the original Windows unlocks, not new XP deductions.

Loadout > Character selects Bunker Guard, Field Medic or Scavenger for the
active seat. Import reads Character= per Windows profile; Rust transfers
remap selectors with their owners. The lobby shows the seat next to the
profile name rather than reporting the roster index as a player number.

- Windows shared Rust tests including gameplay fixtures: 59/59. Host
  including disposable Windows fixtures: 30/30. Local logs under
  ../Temp/rust-career-checks/operator-1797822255276/.
  A first GPU attempt tried to write capture 204 twice; the character
  view now has its own capture 230. Final isolated RTX 4060 lobby test
  verified characters at deployment on Brass Arcade Hardpoint with two
  scripted seats, 10 bots, independent shots and settings across restart,
  full restore, six hashes and return to original. Evidence:
  ../Temp/rust-career-checks/operator-1797822255276/lite-gpu-Lobby-496ad3e3c9dc41aa8c6c40e5abeb21dc/run.log.
- Android app and guest test Java compiled (API 36). API 26 debug links
  matched all 30 generated native methods by name, with C signature checks.
  ../Temp/rust-career-checks/input-link-fixture-06/
  ARM64 SHA-256 150F4F9D303431525A44CCB521572F8412B91FEE233F340EB9721C1DC685675F
  x86_64 SHA-256 327147AA4375EAEFAC3D3F71F2D5C4630EE6DF9B9DA41C9FED44F2BBDF8DCBA9
  These are library checks, not signed APKs. New CareerCheck cases still
  need guest execution. No real profile migration, phone or controller claim.

### Shared combat sound decisions, 2026-12-21 UTC (development only)

RustShell/src/soundscape.rs is now responsible for local and nearby gun
selection, melee, equipment, support, guard voices, impacts, optional
mechanical/tail layers, room loops and their cooldowns. It matches the
legacy Android probabilities using an audio-only generator. The known
six Colditz weapons use IDs instead of the order of a menu. Other weapons
retain their authored sound families. The first seat sets room ambience;
the simulation clock stops the timers under pause. Headshot kills select
one headshot and one kill without the normal hit. Guard voices choose one
call even if three events arrive together. Captions remain independent of
mute. The Windows worker receives typed IDs and reserves a separate channel
for ambience. MCI on Windows and SoundPool/MediaPlayer on Android are
still platform backends. Android copies only active packed events for the
sound worker, leaving HUD rows and older shorter nativeStatus readers intact.

- D:/LiteQA/Temp/rust-career-checks/audio-1797823688761/:
  shared-final.txt 62/62 including exported sound keys, nine map rosters,
  listener attenuation, combined flags, ambience cooldowns and Android
  packet parity. lite-rust-profile-713a93b50b0b4d3b826a8d89e0268e49/host-results.log
  31/31 including actual input and once-only queue delivery for both seats
  on Bunker and Colditz without opening the playback device.
- Android app and guest test Java (API 36), C signature validation and
  both API 26 debug links pass, 31/31 JNI exports. Local link evidence:
  ../Temp/rust-career-checks/input-link-fixture-07/
  ARM64 SHA-256 3BE48B392FE1BE9B14983766C9C6B205CE1FA81CCF0E91D320B393EED3FDB0D2
  x86_64 SHA-256 C1056129E16671FAD73C421BB0E68A77B535056CC59FDAA1113666B2F6537D22
  EffectsCheck.audioFrame is compiled, not executed on a guest. Actual
  sound, levels, sustained playback, suspend/resume and audio device
  loss/recovery remain runtime checks. No new APK or production update.

### Career totals, 2026-12-21 UTC (development only)

Score sorting and profile details now include known credited Windows scores.
Missing Windows death/score records cannot be reconstructed. Human XP,
kills and games and bot XP/kills/deaths still come from the original saved
counters. Windows history and selective transfer use the original profile ID
when present; a name-only row uses the original name, not the Rust callsign.
No invented matches or backfill. The raw export is unchanged. Abandoned
or uncredited runs do not add Windows career score, and repeated non-empty
match IDs count once per owner. Historical score is separate from spending:
the Rust farm receives the previous net wallet plus new Rust earnings only.

Host 33/33 including .NET fixture export, save import, selected restore,
full restore, owner changes, abandoned/duplicate rows and leaderboard order.
The real fixture's 2,521 career score leaves 21 spendable after buying a
miner. Local evidence under ../Temp/rust-career-checks/history-1797824488939/
lite-rust-profile-c123b85cfc114c51ae5f19b5e7c43975/host-results.log.

### Crew rotation and combat identity, 2026-12-21 UTC (development only)

As in Client/LiteBotCareers.cs and Android prepareBotClasses, a Zombies
match starts at a varying offset in the 11 named careers. Deathmatch keeps
its existing order. The same IDs now choose perks, class and mastery, feed
and scoreboard names, spectator caption and saved results. Existing match
IDs are not rewritten. Feed entries are visible to both seats. The most
recent personal kill lasts 1.65 seconds and is red on the killer's seat only.

35/35 host tests including both maps' three-bot wraparound from slot 10,
score routing and independent split cues. RTX 4060 scripted Lobby passed
on Brass Arcade with 10 bots, both independent shots, and six matching
restore hashes. In a separate deterministic combat fixture, P1 shot an
opposing one-HP bot. The banner band had 2,282 red pixels left, zero right;
manual capture inspection confirmed the operator and BOT Casey Ward in
both feeds. This is not a finished match or a physical controller test.
Evidence under ../Temp/rust-career-checks/squad-1797824848360/
lite-gpu-Lobby-648661ee0df34c27b38e1e659aa228d0/capture.ads-231.bmp.

### Shared levels and HUD, 2026-12-21 UTC (development only)

The Rust career table now drives both the Windows preview and Android
menus, loadout eligibility and live level progress. Preserve the shipped
105 thresholds. The Windows bar uses each operator's own prior XP plus
the current run. Team rules show the seat's side, score and leader.
Search displays the seat's objective; Colditz survival shows amulet charge.

Evidence in ../Temp/rust-career-checks/meters-1797825365081/:
- shared-final.txt 64/64; lite-rust-profile-2ff09aa297e141d39d1e707947a88b9d/
  host-results.log 36/36, including the disposable Windows save fixture.
- RTX 4060 scripted lobby / Brass Arcade / two seats + ten bots, six
  restored file hashes and both histories checked. Separate controlled
  kill in lite-gpu-Lobby-11635804aa9044fc9da2b98da2ac26e5/capture.ads-231.bmp:
  51 XP vs 0, XP track change 18 vs 0 pixels, banner red 2282 vs 0.
  capture.ads-201.bmp shows both Hardpoint scores, teams and hill timer.
- lite-gpu-Colditz-c72afc3c948a4436b7bf502574dbff50/capture.ads-201.bmp:
  solo amulet 100, Webley 6 to 5, 12 paced redraws in 403.35 ms at the
  30 cap. Not a throughput or sustained performance claim.

Android activity + guest tests compile against API 36. C header check and
API 26 debug links match 33/33 JNI exports. Local libraries under
../Temp/rust-career-checks/input-link-fixture-08/:
ARM64 CA282E249475CBC289C5ADC48CDABC7E503539130C6288398AD90BF998F6DB79
x86_64 E056A9EF2723F0768CC3B196477B382F1EF58E62A7A61A01ADC7EBF3E04F0ECE
EffectsCheck has not run on a guest or handset for this checkpoint.

### Audio preferences, 2026-12-21 UTC (development only)

Audio in the Rust Windows lobby controls P1's shared speakers. It retains
the original MasterVolume, EffectsVolume, VoiceVolume and GuardSubtitles
per profile, including selective restore. The single-volume Rust preference
is the fallback for older development files. The three Colditz guard lines
use the voice channel. Reactions, ambience and weapon sounds use effects.
Each viewport gets the caption of its chosen callout for 2.25 game seconds
even if output is muted or the playback worker could not start.

38/38 host tests including original profile import, selective restore,
channel isolation, mute, overlapping guard events, and subtitle expiry.
RTX 4060 scripted route set profile 3 to 60/90/80/off, returned to play,
restored six matching members and rechecked that profile 2 stayed at its
defaults. Evidence in ../Temp/rust-career-checks/mix-1797826504533/:
lite-rust-profile-fixture-09/host-results.log and
lite-gpu-Lobby-d0a74f431a864d0d9660bedec359b810/capture.ads-232.bmp.
Scripted inputs and queued gains are not physical-pad or speaker tests.

### Album, 2026-12-21 UTC (development only)

Open the farm, then Card Album or X. Left/right switch designs; up/down
choose a serial. Use the shoulder buttons, Page Up/Down or clickable page
controls for long lists. A, Enter or a click selects that exact copy in
Inventory. Back cancels. Selecting a copy never confirms a transaction.
The original item index (including interleaved miners) is preserved. The
album keeps equipped and listed copies visible with their status.

Host 40/40 including 21 out-of-order serials, other wallets, a mixed
inventory, equipped/listed copies, empty tabs, page navigation and
cancelling an outstanding equip confirmation. This is disposable test data.
Evidence: ../Temp/rust-career-checks/album-1797827065856/
lite-rust-profile-fixture-10/host-results.log.

### Regression checkpoint, 2026-12-21 UTC (not a release)

Use `RustShell/Test-PreConversion.ps1 -OldData <dev72-assets> -Data <current-assets> -Scratch <scratch>`.
The independent builds are from the tagged dev72 shared Android core and the current
working tree. The script does not switch branches. 80/80 short scenarios matched
(240 ticks each, 2,425 events). These cover one and two seats, four multiplayer
rules with three bots on all nine maps, and survival and competitive Zombies
without squadmates on Bunker and Colditz. Checks include position, aim, stamina,
combat, ammunition, upgrades, objectives, XP, inventory, enemy state and action
order with simulation time. Excludes wall-clock timestamps, changed squad
rotation, subjective feel and end-to-end play. This is NOT comparison to a
second C# simulation. Local paths below are under ../Temp/rust-career-checks/.
Replay: replay-fixture-11.

Windows settings now retain per-profile motion, shake, corpse visibility,
HUD style, render scale and filtering. At 100% the world renders directly;
90/75/67/50% reuse a color/depth target with nearest or linear presentation.
HUD and menus stay at output resolution. Desktop tiles reflow for split;
compact display is optional. Damage glass uses four bands and clears on death.
Both class editors now respect weapon-specific red dots. Windows reports
fixed sights and the 300 weapon XP unlock; a replaced gun no longer passes
its optic to the replacement. The preview's explicit "all unlocked" setting
is still recognized. Android quick selection clears the outgoing gun and
deployment ignores unrelated stored optics. No blanket rewrite of old classes.

- Windows fc7b567: 44/44 host cases including restored classes, the 299/300 XP
  boundary, default multiplayer versus survival and separate owners. The
  additional profile test exported from and reopened on the actual disposable
  Windows 0.1.32 engine. Independent shots and controlled XP/reward fixtures,
  not two full human matches. XP/levels/kills after restart: 1192/1/13,
  1194/2/14, ten games each. sights-1797845897562/
  lite-rust-profile-fixture-12/host-results.log.
- NVIDIA RTX 4060 Laptop OpenGL, scripted split Hardpoint, Brass Arcade,
  ten bots. Four reduced scales, both filters, independent views. Glass pixel
  counts per seat at 100/71/53/35/17/72/0 HP: 0/961/2228/3094/4103/0/0.
  Separate kill fixture changed XP and confirmation only on seat one.
  Both shots 6 to 5. Profile selection, PIN, cards #60/75/81 but not #61,
  control remapping, six restored hashes, restart and return to original.
  sights-1797845897562/lite-gpu-Lobby-efd8e3086ee84f5598c5365d937301e0/run.log.
  See capture.ads-204.bmp for class, 233 for album and 234/235 for injury.
  Additional map checks before the editor correction: split Bunker shotgun
  aim/reload and solo Colditz Webley, amulet and 30 FPS limiter smoke test:
  glass-1797844991637/lite-gpu-Bunker-69191b2f16a8457a9cc153423921fb5c/run.log,
  glass-1797844991637/lite-gpu-Colditz-e017b19e9b81483a9bb4df462b95f647/run.log.
- android-regression-1797845197017/: emulator API 31 x86_64 native executables,
  not an installed app. core.log 63/63; windows_geometry.log 1/1 against
  the Windows collision references; mobile_arena.log 3/3 includes idle
  results in both original maps and bot matches through 600 simulated
  seconds; unified_match.log 1/1. API 26 ARM64 and x86_64 development
  libraries linked, all 33 JNI names and C headers checked. Java API 36
  compilation and host LookParityTest (class swaps, per-seat look, touch
  and sprint timing) passed. None of these is physical device evidence.

### Save compatibility follow-up (development only)

The Rust Windows recent-match screen now reads the original Windows
headshots, downs, damage dealt/taken, revives, heals and duration. It counts
50 matches, not 50 rows. Rust journals append optional headshots and
purchases to each human footer, and elapsed match seconds to the end row.
Older shorter footers still parse. An absent field is "-" and not a
fabricated zero. The original exported document is not rewritten. New
journals do not yet collect every historical Windows statistic.

The rerun passed 45/45 Windows host tests plus the additional old-engine
profile and restart test. Local record: ../Temp/rust-career-checks/
history-1797846965313/lite-rust-profile-fixture-13/host-results.log.
The GPU captures above precede this journal-only follow-up.

Android retains the SQLite schema and DeathHandLite.Android.Save.1 format.
The selection path no longer requires Java 9 collection factories or
String.isBlank. The original dev72 D8 output already backported these:
this is source compatibility hardening, not evidence of an old device crash.
See Android/tests/rollback for the independent database and codec probe.
### Portable careers and rankings | 2026-12-21 UTC

- The Android records screen and operator summaries include undated kills
  and matches from Windows. These are not XP, score credit, weekly results or
  synthetic matches. The optional SQLite prior_totals table is keyed by
  owner and restored inside the career transaction; deleting that owner on
  a full restore also removes the totals. The original version-3 store opens
  in either build. Portable preferences retain the source numbers.
- Preserve imported miner IDs across trades and reserve them when assigning
  new Windows IDs. Retain the separate 11 bot slots beyond the 1,000-person
  limit. The last Windows profile still fits operator-999.json.
- In Rust Windows Records, use Y or click All Time / 7 Days. Weekly
  standings use credited dated results, sort by score, kills or matches,
  keep career XP and awards for context, and support X (humans). Opening
  History still opens the full career. New Rust footers add finish UTC ms
  after elapsed seconds; old footers use start plus duration if available.
  No per-frame file reads. New and old formats accept short footers.
- Evidence under ../Temp/rust-career-checks/:
  mobile-return-1797859951764/lite-rollback-fixture-14.log.
  API 31 x86_64 emulator, separate app_process VMs, disposable databases,
  test preference adapter. Actual dev72 code seeded and reopened the DB;
  current production dex and native library imported all and selected
  profiles, using app document intents and a real Windows archive.
  Windows SHA-256 C5160687DE6B06558C432682318A34BAF60357E522A79759087705899C30767A
  from portable6-1797859720127. Android wrote a controlled two-seat result;
  return SHA-256 08FCB1724C2F597076FC4AE379E3769C296C28F00286019DA8F80B80FF1BED13.
  This is not physical controller, phone, live match or interactive picker testing.
- week-1797860249668/lite-rust-profile-fixture-15/host-results.log:
  54/54 including the returned guest file, fresh account/no-result state,
  weekly window, selected import, PIN and both shot owners. Separate
  original Windows engine reopen passed. Intel Arc OpenGL scripted
  two-seat lobby, Hardpoint, ten bots, six identical restored members:
  week-1797860249668/lite-gpu-Lobby-cddb8ed5e7e1463bbececd53dd68a67a/
  run.log and capture.ads-236.bmp.

### Match records and portable results | 2026-12-21 UTC, development only

- New Windows Rust journals append a participant outcome and team after
  headshots and purchases. Bot footers also include logged shots. Counters
  include events already flushed. Standings bonuses enter the match score,
  XP calculation and points balance once. Bot awards use their own activity.
- A selected seat keeps its original team through subsequent exports and
  imports. For old short footers derive the side before changing seat order.
  Previously reindexed saves that already lost their team cannot recover it.
  Legacy mode IDs team/search/hardpoint select their own rules. Do not
  infer a rule from an unspecific old deathmatch label.
- Both hosts distinguish absent action logs from a log with zero shots
  and show undated results without a fabricated 1970 date. The mobile
  query pages results before counting shots by match AND profile. No
  SQLite version change. Count discharges, not pellets or hit events.
- Test roots under ../Temp/rust-career-checks/:
  history-1797862824442/lite-rust-profile-fixture-16/host-results.log
  passed 59/59, including the earlier Android guest export, legacy ten-column
  rows, repeat Blue-only restore, podium bonus and bot award ownership.
  Additional disposable Windows 0.1.32 reopen: XP 1192/1194, levels 1/2,
  kills 13/14, 10 games each. Java API 36 compile, look and archive checks
  passed. PortableSQLite.cjs checked both Java archives in host SQLite,
  including the actual paged query (one shot, zero, absent, next page).
  The added on-guest history assertion was compiled but not run on-device.
- outcomes-1797862350512/lite-gpu-Lobby-247f41c84dd94f6598021336c46875ed/
  run.log and capture.ads-210.bmp: Intel Arc OpenGL scripted lobby, PIN,
  controls and split Brass Arcade Hardpoint with ten bots, both 6 to 5,
  seat-one XP only, six restored files. The fixture exited the match;
  this is not a completed human game, hardware pad check or benchmark.
  This rendering check predates the undated/unknown history display fix.

### Optional match details | 2026-12-21 UTC, development only

The ten tables and 10/15-column original match records have not changed.
The optional top-level `runDetails` array follows `tables` in the portable
document. Each row is [match ID, profile ID, earned XP, active ms, damage
dealt x100, damage taken x100, downs, revives, heals, HP restored x100,
waves survived]. Use null for unrecorded fields. Only the full or selected
owner's rows travel. Never apply an XP award from this metadata. It is
independent of the wallet, profile XP and result transactions.

- Rust retains the extra recorded statistics from Windows exports, using
  ms for seconds, hundredths for damage/healing. New Rust journals export
  participant XP from the committed result and duration from game time
  (whole seconds). The last optional human footer field is restored HP,
  rounded like the Android HUD. Bot healing is not inferred.
- Android reads the extension after the original ordered tables, using a
  streaming reader and the original ID remap. The additive run_detail
  table references (id,p) in run with cascading delete. Writes are inside
  the same transaction. Opening an old database does not alter its SQLite
  user_version. Old app versions do not understand the new archive and
  may drop new stats if they export their own JSON; retain the original.
- Host evidence under ../Temp/rust-career-checks/detail-legacy-1797863650593/
  lite-rust-profile-fixture-17/host-results.log:
  60/60 and separate original profile restart. Actual 0.1.32 test engine
  export through Rust conversion twice retained the 30.25 second match,
  damage 84.75/12.25, 11.5 restored HP, human 1260 XP and bot 1500 XP.
  Windows test archive SHA-256 for the next Android rollback probe:
  0CF9A70E7846291D5A85A389C2BDEB5EEDC4064E35C153FC77336A68298CC977.
  Current API 36 compilation, LookParityTest, PortableSaveTest, both
  PortableSQLite.cjs cases including actual history query and rollback
  passed on host. The guest archive in this host run is from the earlier
  check without runDetails. The updated Android SQLite application code
  and new guest assertions still require Test-CareerRollback.ps1 with
  -Portable pointing at the new fixture. Do not substitute a phone save.

### Terminal combat reports | 2026-12-21 UTC, development only

The Rust match owns per-participant combat counters across respawns.
New Windows journals append stats1 and seven integers to player and bot
footers in runDetails order, starting at damage dealt. Older footers remain
readable. Android reads those same seven values once when leaving or
finishing, on the GL thread after draining actions. Read final score,
weapon mastery, standings and bot rows there too, not from a throttled HUD.
A roster mismatch stops the result write. Store the details inside the
existing result transaction. No per-frame polling of these counters.

Damage counts actual HP loss after armor, not overkill. Self and world
damage count as taken without attacker credit. An instant map clear is
not a bullet hit. Downs mean zero HP outside deathmatch. Count completed
rescues for the rescuer and completed waves for living participants.
Healing counts amulet activations and effective health pickups, not passive
regeneration, respawn or revives. Only the original amulet contribution
feeds XP. A full-health seat now leaves health packs for injured players.

Host evidence: ../Temp/rust-career-checks/combat-health-1797868040366/
- core.log: 65/65 including both maps, full 12-slot damage and split rescue.
  compare.log: 80 cases/19,200 ticks/2,425 events matched the archived
  Android core. The overlapping pickup is a separate intentional change.
- lite-rust-profile-fixture-18/host-results.log:
  60/60 including two selective transfers of Blue's damage and healing.
  Disposable C# restart retained levels 1 and 2, 1192 and 1194 XP.
- API 36 Java compile, LookParityTest, PortableSaveTest, both in-memory
  SQLite archives with the new finish query, Android ARM64 and x86_64
  Rust metadata and JNI header/Clang checks passed. Returned guest file
  still predates runDetails. Neither the new GL final read nor updated
  guest assertions have run on an Android device in this checkpoint.

### Lobby settings | 2026-12-21 UTC, development only

Full transfers use Android's map and deathmatchMap, zBots and dmBots,
skill, survival loot/revive choices, mode and competitiveRule. Restore
lastSplit for Windows without assigning physical controllers. Solo and
split still enforce their own limits without reducing the stored roster.
Old one-map Windows settings migrate on load. Per-profile motion, shake,
corpses and frame cap are shared, with newer choices applied over saved
desktop monitor options. Mobile render target and platform-specific button
bindings remain separate. Aim keeps legacy Android defaults where a profile
has no override. Both editors now support up to 200 percent sensitivity.

Host evidence: ../Temp/rust-career-checks/lobby-save-1797868693421/
lite-rust-profile-fixture-19/host-results.log
62/62 plus C# restart. LookParityTest and both archive/SQLite checks passed.
These are development tests; no APK, installer or device changes.

### Default and custom loadouts | 2026-12-21 UTC, development only

Keep Android's active default kit (slot zero) separate from the five named
slots, including the pistol sight and the quick multiplayer weapon choices.
Custom kits can keep the map starters with their perks and can carry the
all-unlocked-sights policy. Missing or untouched Windows Zombies primaries
mean the authored starting ammo and inventory, pistol in hand, not a new
primary with deathmatch reserve ammo. Splits retain each owner's class.

Host checks in ../Temp/rust-career-checks/starter-classes-1797869699404/
lite-rust-profile-fixture-20/host-results.log:
64/64 including full inventory on both maps for both seats. Separate old
Windows restart, Android Java preference/codec and both SQLite checks passed.
The guest archive is from the earlier test, not a fresh device run.

### Speaker settings | 2026-12-21 UTC, development only

The active first profile controls shared speakers in both games, including
mute without resetting master gain or suppressing guard captions. With no
profile selected Android still adjusts its global fallback. Older mobile
saves without per-profile master or mute use that fallback at migration.
Carry master, effects and voice at Windows precision (0..1000) plus the
old slider (0..10). A legacy edit to that slider takes precedence over a
stale exact value. Previously saved Windows mixes without mute remain on.

Host evidence: ../Temp/rust-career-checks/speaker-mix-1797870071994/
lite-rust-profile-fixture-21/host-results.log:
64/64 plus independent C# restart, Android LookParityTest, archive codec
and SQLite reimport. Includes 744/1000 master round trip, separate owners,
and old-slider edits. The added Android selective restore instrumentation
and Windows scripted mute navigation still need runtime exercise. These
checks are not audible playback, a signed build or a phone test.

### Per-seat Select gestures | 2026-12-21 UTC, development only

Windows Back/Select taps toggle that player's map; hold for the original
280 ms to view that seat's standings until release. Android keeps its
350 ms gesture. Cancelling a press on disconnect or pause must not act
as a tap. Targeting takes priority. Pause and results remain global.
In this earlier checkpoint, solo Tab and M only acted while held.
The Windows input audit above supersedes that behavior for Tab.

Host evidence: ../Temp/rust-career-checks/seat-boards-1797870538484/
lite-rust-profile-fixture-22/host-results.log:
67/67 with simulated XInput and HUD vertex bounds at three sizes,
including 1281x721. Independent old Windows restart, Java gesture test,
portable codec and SQLite checks passed. Frozen gameplay pixel checks
237/238 and hardware controls still require a fresh runtime pass.

### Match recap and award notifications | 2026-12-21 UTC, development only

Rust Windows now queues new achievement notices separately for each human
viewport. A finished match returns a recap only after its journal and rewards
are successfully committed. The recap uses those same XP, bonus, team,
combat and award results for the selected profiles and the actual deployed
bots. An early exit skips the podium and recap. Left/right or the bumpers
cycle players; Records opens above the recap. Play Again goes through the
normal launch checks. Deathmatch uses the local calendar week containing
December 25 for the holiday bot mix, not a permanent difficulty change.

Host evidence: ../Temp/rust-career-checks/postgame-1797870996750/
lite-rust-profile-fixture-23/host-results.log:
71/71 including award queues, slot rotation, debrief controls, scoring,
viewport bounds, and all seven possible weekdays for Christmas. The
independent old Windows profile restart, Java portable archive and host
SQLite checks passed. These are not a new rendered recap capture, a full
controller playthrough, or installed Android evidence.

### In-match controls and pause | 2026-12-21 UTC, development only

- The Rust Windows match now has Resume, Standings, Controls for each
  deployed seat, Audio and Display (P1), Credits, What's New, Return to
  Lobby and Exit Game. Start/Escape opens it; B/Escape backs out one
  page or resumes. Both exits require choosing the second confirmation
  row. Closing the window remains an explicit exit.
- Use the lobby's existing editors. Apply in Controls commits a draft to
  the match; cancelling the editor drops it. Audio and display changes
  take effect at Resume. Persist these preferences for the participating
  owners only, after committing the match. Starting muted does not preclude
  starting the sound worker later. The full-screen opaque menu skips world
  and per-seat HUD rendering and limits pause redraws to at most 60 FPS.
- Disconnect pauses split play. Reconnect, then explicitly resume. Pad
  actions held through Resume (including triggers) require a release.
  Analog navigation cannot be captured as a physical button binding.

Host evidence: ../Temp/rust-career-checks/match-menu-1797871941415/
lite-rust-profile-fixture-24/host-results.log:
76/76 including simulated XInput, keyboard/mouse, three vertex layouts
and swapped profile bindings. Independent old Windows restart, Java
portable archive and host SQLite checks passed. Frozen GL captures 202,
240 and 241, actual pad reconnect and speaker output await a runtime pass.

### Selective Android aim settings | 2026-12-21 UTC, development only

An older Android save may have no per-owner aim fields. Like the Windows
reader, the mobile selective import now materializes the source look speed
and ADS mode under the new owner ID before applying individual overrides.
An absent global uses the original mobile 100% and toggle defaults. This
does not replace an existing owner's settings or change full restore.

Android API 36 app, instrumentation and rollback code compiled with JDK 17.
LookParityTest and PortableSaveTest passed on the host (classes under
match-menu-1797871941415/java-fixture-25).
The actual SharedPreferences/SQLite import tests in CareerCheck and
CareerRollback are extended but still require a guest run.

### Shared weapon wheel | 2026-12-21 UTC, development only

RustShell/src/wheel.rs selects by owned inventory position, not weapon ID.
Tap Swap to cycle. Hold for 250 ms and use the right stick (left as a
fallback), release to equip or recenter to cancel. Two weapons line up
left and right. Larger inventories start at the top and page in eights;
changing pages clears the pending choice. Each player has a separate wheel.
Windows suppresses captured buttons until released; Start, loss of focus,
disconnect and the map cancel a pending wheel. Page hints follow each
player's actual bindings. Android's default LB/RB are Throw and Cycle
Item, not Wall Sight and Throw. Its JNI inventory read now returns a
selection computed from the same snapshot without another JNI round trip.

Host evidence: Temp/rust-career-checks/wheel-1797872988415. Shared Rust
67/67 including inventory sizes 1 through 64; Windows 76/77 then the
remaining Android-writer test passed separately after setting the omitted
DHLITE_JAVA_PROBE to the same directory. The separate legacy test and C#
reopen passed (XP 1192/1194, kills 13/14, ten games each). API 36 Java
sources, host controls/portable-save checks, both SQLite probes, generated
JNI header checks and Rust metadata for ARM64 and x86-64 passed. Split
checks used simulated XInput and HUD vertices, not a display or hardware.
Still check both layouts, remapping, disconnect and page changes in live
GL and GLES matches before release.

### Analog controls | 2026-12-21 UTC, development only

The original Client/DeadSignalNative.cs NormalizeThumb, ApplyAnalogCurve
and ControllerTriggerThreshold are the references. Windows XInput normalizes
the negative and positive halves separately. Both hosts apply the same
24% per-axis dead zone, then 65% linear / 35% quadratic response in Rust
for movement and look. Android still honors a larger hardware flat range.
The wheel uses the stick direction before the gameplay curve, not keyboard
or touch input. Analog fire and ADS begin at 28% (72 out of 255). Menus,
touch movement and mouse gain do not use the gameplay stick curve.

Temp/rust-career-checks/travel-1797873606100: 68 shared and 78 Windows
tests passed in full, plus the separate legacy profile/restart test,
Java host controls and save readers, both SQLite import checks, generated
JNI headers and ARM64/x86-64 Rust metadata. Includes half-travel selection,
axis isolation, device flats and trigger boundary cases. These are
synthetic inputs, not physical controller or installed gameplay results.

### One roster for both hosts (2026-12-21)

Android now passes the authored rules and armory bytes through JNI to
Rust content::compose, the same implementation Windows uses. It preserves
the original weapon indices rather than sorting names, including the Beacon
between Colditz and the extra multiplayer guns. The two Bunker skin optics
are not weapon slots. Windows no longer loads both extra base banks when
starting Zombies or rereads a bank already loaded as the selected map.

Temp/rust-career-checks/banks-1797874123088: original_weapon_and_skin_order
checked every saved position against both exported data roots (nine
multiplayer banks of 29, two Zombies banks of 23). The equivalent-tick
test, 68 shared and 78 Windows tests, C# reader restart, Java host checks,
SQLite schema round trips, generated JNI header syntax checks and Rust
metadata for both Android targets passed. The prior guest return file is
a frozen fixture, not evidence of a new guest run.

Pending: run Test-CareerRollback.ps1 with -GameData on the isolated guest
to compare the legacy Java composer and both seats' live inventory and HUD
through JNI. Run Test-UnifiedHost.ps1 on the GPU: wheel captures 242/243
and standings 237/238 must leave the other seat unchanged.

### Portable profile ownership (2026-12-21)

Two failures reproduced on the development host and passed after the fix:
two valid Android names differing by case of an accented letter blocked
the whole transfer, and a human named Morgan Blake [Bot] caused the real
bot's same-match score to disappear. Keep SQLite NOCASE semantics for
converted profiles. Resolve portable wallets by original ID and name;
ID-less mobile match rows are bot rows, not a fallback to a same-name
human. ID-less legacy Windows rows still use their original name lookup.
No schema changes or writes through to the original store.

Host evidence under Temp/rust-career-checks/banks-1797874123088:
names-baseline.exe failed both targeted tests, names-fix.exe passed both
and the full 80-test Windows run (lite-rust-profile-fixture-26).
Both Android schema fixtures verified SQLite name collisions in memory.
The legacy C# profile/restart check passed separately.

### Shared static map layout (2026-12-21)

Scene::minimap builds a cached list of exact open-floor rectangles.
Windows references the same plan for the lobby and either viewport.
Android uses the shared scene reader and an ARGB buffer at the original
tile resolution. Classic and multiplayer variants reuse one bitmap per
scene. The game still draws contacts and objectives separately.

Temp/rust-career-checks/maplayout-1797875185665: all 23,966 original tile
colors and coverage counts matched across nine exports. Drawing one map
of each type went from 1,310 rectangles to 887; Colditz went from 202 to
95. This measures static geometry, not FPS. The 68 shared tests, three
map tests, Java compilation, controls and transfer fixtures, native header
and both Android target metadata checks passed. The older Java offset
reader remains in CareerRollback for the pending guest pixel comparison.

### Rust texture selection and reload poses (2026-12-21)

The development Windows host supplied only slots 384-391. The Bunker
regression failed at 392 even with all the files present. Android loaded
the selected humans but not every bot's replay reload. Both hosts now
call content::texture_plan followed by match_textures on the GL thread.
Actor sheets 300-323 and poses 384-407 follow the same three character
rows in solo, split and replay. Keep all eight poses per human avatar,
plus long-gun reload for bot-only rows, including dead participants.
Live bots use the same reload phase as replays. Multiplayer does not
upload zombie sheets. The phone queries the texture limit once per GL
context. No texture data, combat timing or save formats were changed.

Temp/rust-career-checks/sprites-1797875681897: old-slots.exe reproduced
the failure. 69 shared tests, 4 map tests on each export, 80 Windows host
tests, old C# profile restart and two SQLite fixtures passed. Java app
and tests compiled; Android host look and archive tests, NDK JNI header
checks and Rust metadata for ARM64 and x86-64 passed. CareerRollback
now exercises the JNI plan across modes; executing it on a guest remains
required. No Android device or FPS claim.

### Windows OpenGL run and portable controls (2026-12-21, development)

Under Temp/rust-career-checks/sprites-1797875681897/ the NVIDIA GeForce
RTX 4060 Laptop GPU reported success for the following scripted scenarios:

- lite-gpu-Lobby-15b7f9d4ce124f149619bf7149a52b85/run.log: Hardpoint on
  Brass Arcade, profiles 3 and 2, ten bots. Restart, profile-specific input
  and PIN, farm, export, cancel/restore, fifth profile and return to original.
- lite-gpu-Bunker-033188df08f64e548ff80cd004bb8ea4/run.log: two seats,
  eight shotgun poses, 18 live aim/fire/lower/reload ticks. Both shooters
  consumed one shell. Either player's wheel or standings changed zero
  pixels in the other viewport. The full-ADS capture (100) shows the dot
  centered on both views. These are scripted inputs, not two real pads.
- lite-gpu-Colditz-913e8b9574874f77a004ebf7b468662f/run.log: solo Webley
  6 to 5 and twelve redraws in 404.5 ms at the 30 cap. Not a frame-rate
  benchmark. This executable predates the subsequent live/finished table
  column sizing, wheel hint isolation and extension-independent export.
  Check updated captures 237, 238, 242 and 243 before signing off the HUD.

Mobile keyboard and pad preferences encode different things: Android
stores logical actions by physical pad button, Windows stores buttons by
action. Translate shared face/stick-click swaps and the 35 keys common to
both, keeping platform-only options. Retain the projected values next to
the native Windows mapping. A changed or reset phone setting should win
over the matching projected key, not wipe untouched native assignments.
Older PC bindings without a projection stay authoritative on first import.

Regenerate windows.dhlsave with the current phone_pc_phone fixture for
Test-CareerRollback.ps1 -Portable. Nova uses I to move and Y to jump.
Check her controls after full import and after selective import into slot
2, leaving the first occupant alone. Edit forward to B and stance to A
in the Android fixture. Return guest.dhlsave as DHLITE_GUEST_RETURN to
the ignored android_sqlite_round_trip test. An older retained archive
can verify prior history but does not qualify the current binding changes.

Host verification through b736ec1 is recorded below. Do not use the
earlier GPU run or retained Android archive as evidence that the newer
edits passed on a GPU or device.

### Combat HUD parity (2026-12-21, development only)

The opt-in Rust Windows HUD now reads all four shooter feedback channels
from the shared match report. Compare Android HitMarker.draw: white hit,
red kill, gold headshot and red lethal headshot with gold ticks. Keep
the two-pass outline and clear center, including ADS. The Beacon ring
uses a cached unit circle; the sidearm retains its open top. The Windows
hip reticle stays hidden while reloading. Do not hide hit feedback during
reload. Dead seats do not show aim, hit or XP indicators.

The minimap and score feed leave a row for the local player's streak,
UAV seconds, threats (including helicopter lock) or Colditz healing.
Use the current seat's bindings. The controls view reflects a connected
pad; keyboard still works in solo. Reload the labels after pause changes.
Search elimination differs from ordinary respawn; Fire/Use skips replay.

Pending verification: Test-UnifiedHost.ps1 with the HUD-enabled cases. The GL
check isolates each seat against black and tests white/red/gold masks,
the central aiming area and the opposite viewport separately from glass.
It does not prove physical controller use or real combat timing.

### Transfer ownership follow-up (2026-12-21, development only)

Keep the v1 save envelope and preference keys. The Rust importer now
partitions the settings once, using the roster's numeric owner index.
For selected restores on Android, PortableSave.selectedKey looks up the
destination ID directly. Neither compares every setting against every
person. Do not interpret numeric class, map or optic suffixes as IDs.
Device-global settings stay on the receiving device for a selected import.

Run Test-ProfileRoundTrip.ps1 with -AndroidJar. In addition to the existing
windows.dhlsave and android.json fixtures, rust_match_after_phone_import
writes mixed.dhlsave with a Windows match after an Android import. Restore
that combined archive natively, then have PortableSaveTest read it and
return just the mobile member as mixed-return.dhlsave. Require the same
net wallets, XP, games, run count and each shooter's UTC and owner once.
Also check 1,000 people with remapped touch settings, distinct 1/10/101
IDs and unrelated keys. These are disposable host fixtures, not tests of
the on-device picker.

### Shared marker geometry (2026-12-21, development only)

RustShell/src/hit_marker.rs owns the offsets, shape, width and two-pass
order for normal hits, kills, headshots and lethal headshots. Windows
draws these strokes with the existing GL palette (the two yellows share
one gold swatch). Android keeps its ARGB paint and caches one small stroke
table for both seats. No extra JNI call on subsequent hits. Both paths
use the shooter's HUD status, not a global last hit.

Check the host stroke table and reticle tests. On the isolated Android
guest, run Android/tests/rollback/Test-CareerRollback.ps1 with -GameData
for the new native table (banks only, not the old seed or reopen). Use
CareerCheck for actual Canvas colors, clear center, headshot ticks and
paint restoration. Source inspection alone is not an installed test.

### Camera-dependent reticles (2026-12-21, development only)

The original Windows solo and split reticle fades with 1 - 1.55 * ADS,
except over the shoulder where strength stays at 0.78. The former Rust
views hid the reticle above 52% ADS even if no gun sight was visible.
Windows also suppressed it during reload. Use the actual camera selected
by world_renderer::view per seat, including a boom forced into first
person by nearby cover. Hip reticle alpha, hit feedback and the 850 ms XP
label are independent. Android uses the existing nativeDraw return value:
low byte for sprint flags, then one alpha byte per seat. No additional
camera collision pass, action, preference, archive or audio layout change.

Pending: Windows shotgun sweep with the new alpha
assertion; installed EffectsCheck.sightBlend and shoulderCues on both maps
in both seat orders. A guest pixel capture of the HUD and an actual pad
check remain distinct from testing just the native frame result.

### Serial host check, 2026-12-21 UTC (not a release)

Revision b736ec1f1dc9167eaa3fb126f0a633600b601208. Reused the unchanged
Rust core library and dependency cache; compiled the Windows unified test
host with rustc, and the changed Java classes and guest test sources with
JDK 17, API 36 and a 256 MiB heap. No APK or new graphics run in this pass.

- All 94 Windows host tests passed serially (no skips), including seat
  boundaries and reticle vertices, ADS/XP fades, support notices, mapped
  input, legacy archives, selective restores and interrupted transfers.
- The old C# reader accepted the Rust restart: P1 1192 XP / level 1 /
  13 kills; P2 1194 XP / level 2 / 14 kills. Both showed 10 matches.
  The separate legacy reader compatibility test also passed.
- LookParityTest and PortableSaveTest passed. The Windows layout was read
  and edited using Android classes, and selectively restored on Windows.
  Both mixed-history views matched (one credit per run, UTC, shot owners,
  balances). PortableSQLite checked both schema fixtures including PINs,
  listings and event ownership. android_sqlite_round_trip used an earlier
  guest archive; this did NOT exercise the new mappings on a guest.

Local evidence under Temp/rust-career-checks/sprites-1797875681897:
input-fixture-27 (including windows.dhlsave)
and lite-rust-profile-fixture-28/host-results.log
SHA-256 CFCEA3B2D8D57428482169B6F3B57EF0FE9286C8D0B6943CC907A3F22198E8DA.
Use the new archive for the next disposable guest pass. Still recompile
and verify the new Android native bridge on both supported ABIs.

### Records follow-up (source only, after b736ec1)

The Rust Windows Records page now fetches history in batches of 50
matches per profile, not a fixed lifetime limit. At the end of the loaded
lines, the same scroll, Next, D-pad or confirm input continues to older
matches. A plus after the line total means there may be more. Native
directories are consumed once per visit. The existing imported JSON
snapshot is decoded once when first needed; only summary fields for the
chosen owner are retained. No save, action log, wallet, or XP is rewritten.
Human profile history shows available points and GOLD separately from score.
The ranking is cached for the lifetime of this immutable roster view and
invalidated on changes to period, sort or filter, not cursor movement.
Android weekly ranks and overview totals now use an inclusive seven-day
window ending at the same as-of time. Lifetime results retain undated rows.

Not covered by the preceding 94-test pass. Next serial host run: check
history_pages_cross_from_native (102 selected matches, 101 other-player
records), windows_run_details (51 rows), redraw_and_selection (1,000
people plus 11 bots), and weekly_cutoff. Recompile Android Careers and
CareerCheck, then run the installed checks for future results and the
exact seven-day boundary. Check actual page navigation and list rendering
on the next isolated graphics pass. No speedup measured or release issued.

### Records parity follow-up (2026-12-21 UTC, development only)

References: Client/DeadSignalNative.cs RefreshLeaderboard, Client/LocalJsonStore.cs
Leaderboard, Android MainActivity page 3 and Careers.rankings. In Windows
Records use the left stick click, F or Find Player. The name grid is the
existing callsign keyboard with a FIND action, not an identity update.
The case-insensitive substring search includes inactive profiles, respects
Humans Only, and is independent of the seven-day cutoff. Select a result
to open its history. Back returns to the results, then to the same ranked
row. Direct keyboard entry and the grid use the existing ASCII name subset.

Best Wave uses each credited match's wave, not the number of cleared
waves. On first opening Best Wave or 7 Days, Windows collects both from
the same pass over imported records and native result summaries. A match
without a date can establish a lifetime high but not a weekly high.
The normal all-time board excludes bots without career activity, while
Find Player can still display them. For kills and wave, ties go to score,
then name. For score, ties go to best single score, kills, then name.
These are read-only aggregates, not new wallet or profile fields on disk.
On Android, a new finish stores the same match UTC for all participants.
Action timestamps are independent. No old timestamps or saves are rewritten.

Pending on this source: serial Windows host tests (records_find,
records_waves, weekly_cutoff and prior history/transfer cases), Java
compilation and Android CareerCheck with both sides of the exact seven-day
cutoff. RustShell/Test-UnifiedHost.ps1 -Case Lobby should capture the
search keyboard (244), P2 results (245) and weekly waves (246), enter
the right history and restore the selection. Also test live controller
input, not only navigation commands. No compiled or installed claim here.

### Match and farm transfer check (2026-12-21 UTC, development only)

This supersedes the pending **host** checks above, not the pending device
or graphics checks. The Windows ledger shows earlier Android receipts and
new local receipts without replaying old payouts. Use Left/Right on Ledger
to select a transaction, A/Enter to inspect, B/Escape to return. A local
number identifies an immutable trade file, not a mobile transaction ID.
One journal operation can have multiple wallet receipts. Recorded mining
groups, recipient credits and net costs including fees are derived during
replay. Android keeps its SQLite schema and displays System entries even
without a profile. An imported ID is retained; new mobile IDs follow the
highest imported one. Existing mobile entries without details are not
rewritten to infer amounts or timestamps.

History orders dated imported results newest first, then undated results.
Credited, identical retries for the same immutable owner and match share
one result. Different split seats keep separate records. Conflicting
copies abort portable export before creating the target file.

Serial check with the cached unchanged Rust core, a newly compiled Windows
test host, and Android JDK 17 / API 36 classes (-Xmx256m):

- 107/107 host cases, including 102-match history, 1,000-profile rankings,
  exact weekly boundaries, sparse IDs, interrupted saves, independent seats,
  and per-wallet mining, fees and trades. 34 focused and three Java readback
  cases are included in the 107, not additional tests.
- The separate Windows compatibility case and old C# engine reopen passed:
  P1 1192 XP / level 1 / 13 kills, P2 1194 XP / level 2 / 14 kills,
  10 matches each. No production profiles opened.
- Android LookParityTest and PortableSaveTest passed. The mixed Windows
  archive returned through Java with a transfer to profile FIVE (a different
  seat after compaction), preserving both balances and the fee. Node's
  in-memory SQLite check executed the actual ledger query on Android and
  returned fixture tables, including a signed adjustment, unowned row,
  block range and pagination snapshot. The Rust android_sqlite_round_trip
  case consumed a previously produced guest archive, not a new device run.

Evidence under ../Temp/rust-career-checks/sprites-1797875681897/:

- lite-rust-profile-fixture-29/host-results.log
  SHA-256 CB16B0800D4BC5603D40C4DC25CF4F1D02DF1F6FFD345D0A5DCCBC7ECBD7F382.
- input-fixture-30/windows.dhlsave
  SHA-256 7BBD543FC06705094E1F9F87900EA07029C47AED249521ECB25BED56744D07DF.
  This folder also holds mixed.dhlsave, mixed-return.dhlsave and the
  Java fixtures. Reproduce with RustShell/Test-ProfileRoundTrip.ps1
  using -AndroidJar and an isolated old engine, then run
  `node --no-warnings Android/tests/PortableSQLite.cjs <fixture-dir>`.

Pending: fresh Windows GL Lobby captures 244-247 including ledger details,
both split HUDs, Android native rebuild and installed Activity/CareerCheck
with an isolated guest store. The GL script was syntax checked only.

### Live standings (2026-12-21 UTC, development only)

Compared the port with Windows Lite's CompareFreeForAll, BuildDeathmatchScoreRows,
LiveTeamLead and DrawLiteLiveComparison. Windows split now compares kills,
score and the current spendable balance in both seats. An expanded map,
wheel or support target only hides the comparison on its owner's side.
FFA shows the leading operator (including a BOT prefix) or a shared lead.
The two seats use one match header and clock. Personal wave totals, XP
and objective instructions stay separate.

RustShell/src/live_board.rs orders display slots for Windows and Android.
FFA compares kills, then fewer deaths, then score. Competitive Zombies puts
the competing humans first by points; survival and team rows use score,
kills and fewer deaths. Callsigns without bot badges settle display order
only. No sorted buffer is passed to the save writer, payouts or team allocator.
Android uses the published snapshot, never the live simulation across threads.
The operator column shows the bot badge before long names can be shortened;
the local player's row is highlighted and numeric cells scale independently.

Verification checklist (not a release or a new APK):

- Source checks only: rustfmt, PowerShell parser, diff whitespace and
  Java/JNI/Rust declaration review. The prior 107-test result is not evidence
  for the new implementation. No career or portable-save schema changes.
- Pending Windows host tests: live_board, board_ties_use_callsigns_not_bot_badges,
  split_comparison_updates_when_a_purchase_changes_only_the_balance, then
  the complete serial suite and legacy/portable round trips above.
- Pending isolated Test-UnifiedHost.ps1: Lobby 248/249 checks the displayed
  bot leader then a tied P2, with pixel changes in both headers. Bunker 250
  changes P2's balance alone, checks both views and restores it. Keep the
  Colditz pacing run and the earlier Lobby transaction/records captures.
- Pending rebuilt Android bridge and installed disposable guest: CareerCheck
  exercises order, ties and buffer sizes; MatchStartupCheck checks live
  kills and both split comparison lines, then directly toggles each panel
  in turn to check all bot labels and the other seat. This panel fixture
  is not a controller-input test or a physical phone result.

### Split display and control guide (2026-12-22 UTC, development only)

- Reference: the prior Windows Client/DeadSignalNative.cs display choices and
  GameBranding.cs help, plus Android MainActivity's split quality and diagnostic
  preferences. This restores the intent in the Rust Windows game. It does not
  copy the old Windows software renderer or expose its full internal profiler.
- Lobby and pause Display now include Split Quality and Diagnostics. Balanced
  uses the regular world scale, Quality uses 100%, and Performance caps it at
  67%. Only a two-seat world changes. Solo and the full-resolution HUD keep
  their normal presentation. The primary profile controls the shared window.
  The readout uses actual per-view target dimensions, including direct-render
  fallback, and successful frame presentations over at least half a second.
  Resume, focus changes and a resolution change reset the sample. Captures
  are not timing samples. This is not an independent GPU benchmark.
- How to Play in the lobby and pause menu reads each player's actual
  bindings. Split shows both controllers, solo adds mouse and keyboard.
  Key labels are display-only; serialized bindings keep their old names.
- Restore old Windows SplitScreenQuality (or the older assist flag when
  absent) and DiagnosticOverlay. Exchange splitQuality and diagnostics via
  Android's existing profile-specific keys. For old Rust preview preferences
  read only missing values from the original base.dhlsave before renumbering
  selected profiles. Explicit Balanced and Off must win. Leave the input
  archive unchanged. Do not reopen it for this step on complete preferences.
- Static checks: rustfmt on changed modules, PowerShell syntax, five lobby
  groups against 53 labels and their row bounds, and git diff whitespace.
  These do not establish compilation, on-screen legibility or save parity.
- Pending: serial host tests including old_preview_only_recovers_unknown_settings,
  split_quality_preserves_solo_scale, diagnostic_rate, guide navigation and
  portable_settings_follow_owner. Run PortableSaveTest, the SQLite fixture
  and legacy restart with disposable profiles in addition to the board cases
  above. The prior 107-test run predates both changes.
- Pending isolated GL: Test-UnifiedHost.ps1 Lobby must open and leave the
  guide (251), set 90% normal scale, Performance and diagnostics, and check
  the rendered 67% world plus both diagnostic regions. Repeat Bunker and
  Colditz checks. A simulated binding or generated fixture is not a physical
  controller, phone or completed match result.

### Host verification at 85a6f51 (2026-12-22 UTC, development only)

Using the cached Rust core and a freshly compiled Windows shell, all 117
serial host tests passed. The 45 focused and three Java readback tests are
subsets, not additional passes. The separate compatibility probe and C#
engine reopen passed: XP/level/kills/games were 1192/1/13/10 and
1194/2/14/10. LookParityTest, PortableSaveTest (including selected display
owners and truncated files), and PortableSQLite.cjs for both archives passed.
These used the Android Java code on the host, a previous guest return and
disposable data, not a new Android installation or the user's saves.

Evidence under ../Temp/rust-career-checks/sprites-1797875681897/:

- lite-rust-profile-fixture-31/host-results.log
  SHA-256 C467DD9D992FEE611E46B424A4FC107F603EDC7D31B1134FD7F5AACD5FF872F5.
- input-fixture-32/windows.dhlsave
  SHA-256 6FD13749FA44DE5BAA1274B0E8727B4587B5795C073588A637771CF867ECC21C.
- live-board-gl.exe, SHA-256
  EF8E66C900E58851EC2DFFE63068B8865063FBD1773CA43FECD025D49BFB6F79,
  Intel Arc OpenGL. Each of the three isolated runs has its own run.log.
- lite-gpu-Bunker-4d849610c2384a2d8691bca38a6b0bcb:
  split Bunker passed floor/ceiling, eight shotgun poses, 18 live ticks,
  independent boards and wheels, and wallet changes [0, 994] in both views.
- lite-gpu-Colditz-3968367020234ca09fa9cd5fff1978be:
  solo Colditz passed Webley 6 to 5 and 12 paced frames at the 30 cap in
  404.7 ms. This short pacing test is not a sustained performance claim.
- lite-gpu-Lobby-edbf80a73a2f4c5691b3fdaba956db29:
  split FFA tie (1,143 changed pixels each), diagnostics (322 x 378 world,
  252 bright changes each), XP, kill banner and restart passed, then the
  verifier failed. Compare capture.ads-236.bmp (PROFILE 2) with 244 (AB).
  The test searched for the later callsign before the rename took place.

The corrected script searches PROFILE 2 immediately after the match, then
uses the controller grid to search AB after rename and restore (244/245/252).
Both must open the same owner's one-shot match. Production search, career
data and the previous failed run are unchanged. Rerun the isolated Lobby
case to verify this script and the later guide, ledger and restore screens.

### Lobby rerun and Android bridge, 2026-12-22 UTC

Development only. On `2a3f79b`, the isolated Intel Arc OpenGL Lobby check
passed. Evidence under `Temp/rust-career-checks/sprites-1797875681897/`:
`lite-gpu-Lobby-51014fffda464b59b8418b554f003a40/run.log` and captures
201 (two independent views), 251 (guide) and 252 (restored history).
PROFILE 2 and the renamed AB each showed the same one-shot match. The
script checked the wallet, cards, PINs and six restored members. The
two-seat Brass Arcade Hardpoint session with ten bots was exited, not
played to its natural end. The test executable SHA-256 was
`D0D32DC6B8EDE8E0A691F24DFB35F325972A9C3210BDE10151FBC2171EAAAA94`.

The first Android link rejected stale test headers for nativeInput and
nativeInventory. Generating headers from the current Java compilation and
including them in each bridge build verified 39 declarations and exports
per ABI. Development artifacts in `Temp/rust-career-checks/` (not APKs):

- `liveboard-aarch64-linux-android-10e6a40b4662412b9e87081329f9266c`:
  header SHA-256 `A466FDE56E1EC7A223DD9B1D415A8B8E4C0D822BF4EAEECB9610A649778EE102`,
  library `4DB664CE0901C6A7CB185E4086DC4EE1906F9C68F5514F967383D03009738CEA`.
- `liveboard-x86_64-linux-android-d91b3a6285dd471681505a16ae3da34c`:
  library `EF41198A0DE9C7C26B1B9DD5075B98D564D77DA10BBC1B34DA8A05BAAA6D11E9`.

The 256 MiB Java rollback preparation completed under
`Temp/rust-career-checks/display-probe-1797905720280/`:
`qa.zip` SHA-256 `1CCE159C529B8DF5B8AADD377AC2FE9E5DEA404A88AA3A7750D317F6F2579F04`,
`current.zip` `BC24A1E6E1F4B064707A77F9F32D4366610B3929BB1C2E7C8A1DE9FAAC2B9985`.
Both contain test-stage DEX, not an installable game. The cached serial
Windows test command exited 0 but output ended during test three. Only
the two live-board passes were individually observed. Repeat the readback
with captured output and require six passes before crediting the remainder:

```powershell
# From the sprites-1797875681897 test directory, with Windows test data configured.
$env:DHLITE_JAVA_PROBE = (Resolve-Path 'input-fixture-32').Path
$env:DHLITE_INPUT_PROBE = $env:DHLITE_JAVA_PROBE
$log = "readback-$(New-Guid)"
$p = Start-Process -FilePath ./returned-tests.exe -Wait -PassThru -WindowStyle Hidden `
    -RedirectStandardOutput "$log.log" -RedirectStandardError "$log.err" `
    -ArgumentList 'android_writer_files_open mobile_view_of_mixed_archive portable_settings_follow physical_bindings_follow live_board:: --include-ignored --test-threads=1 --nocapture'
Get-Content "$log.log"
if ($p.ExitCode -or !(Select-String -Path "$log.log" -SimpleMatch 'test result: ok. 6 passed; 0 failed')) { throw 'Incomplete readback' }
```

Next: use the [guest procedure](Android/tests/rollback/README.md) with
`-GameData` and `-Portable`, including the tied-bot award check and a new
SQLite return for both display owners. A previous guest return cannot
certify the new edits. These link and Windows results are not a guest run,
installed Android test or physical controller check.

### Portable profiles and match receipts, 2026-12-22 UTC (source checkpoint)

An untouched class slot or map-starter choice can be the only evidence of
a Windows player. The portable export now counts a selection for that exact
owner, without exporting all four reserved seats. The Android snapshot
still uses the same person IDs, class keys and ordered run columns.

Windows history now reads the finish timestamp when recorded, with the
older start-plus-duration fallback. Each seat's unspent points come from
the player or bot footer or the portable row, never the career wallet.
For old PC matches, an explicit buy count wins over the per-weapon wall
purchase counters. Absent balances stay null through export; Android
shows a recorded zero but omits unknown balances. No changes to award,
spending or wallet calculations. Earlier exports that already replaced a
missing balance with zero cannot be distinguished from a genuine zero.

Verification pending on this revision:

- Rebuild the host tests; run `portable_selection_only`, `matches_use_saved_seats`,
  `windows_run_details`, `legacy_balances`, `absent_log_and_missing_date`,
  `history_pages_cross_from_native` and the existing portable round trips.
  The six-case readback above uses an older binary and cannot certify this work.
- Refresh the current Java and rollback DEX pair. In the isolated Android
  guest, check `CareerRollback.portable` against the PC archive: the two
  players in match abc should have 130 and 9 points left, 2 and 0 wall
  purchases, respectively. Check the same score with a NULL and zero
  balance using the production text formatter. Then return the archive to
  Windows and repeat both ignored `android_sqlite_round_trip` cases.
- No installed saves, builds or distribution packages changed in this step.

### Selected farm activation and legacy rulesets (development, December 22)

- Android now keeps the imported player's farm activation on selected
  restore, as Windows does. This does not grant a miner, copy shared
  assets, refund points or change other players' choices. No format change.
- For old multiplayer results with no recorded ruleset, Windows preserves
  generic Deathmatch rather than guessing Free for All. Explicit rule zero
  still means Free for All. The original portable row survives re-export.
- Verification **pending** alongside the preceding checkpoint. Rebuild
  before running `phone_pc_phone_retains_owners_loadouts_actions_and_net_wallet`
  and `absent_log_and_missing_date_are_not_zero_shots_or_a_1970_match`.
  Regenerate the Android probe from these sources. Check the selected
  PC profile moves to slot 2 with 143 points and no GOLD, keeping the
  existing first profile unchanged. The legacy activated profile should
  carry 2,501 points, without the miner or a refund. No release changes.

### Records parity, December 22 (source only)

- Android Records now offers matches played and career XP in addition to
  score, kills and best wave. Match ties use score, then name. Weekly
  matches exclude undated career counts; switching from XP to the weekly
  board selects total score, matching Windows. Public profiles identify
  bots and show matches, kills, recorded deaths, score, best score and
  best wave. These are read-only queries over the existing database.
- Windows match history uses lobby mode names for native and imported
  matches and wraps long results with their team. A converted mobile
  row lacking its original rule is displayed as generic Deathmatch
  even if an earlier conversion wrote `dm` in the preview. No save rewrite.
- Pending: fresh serial host suite including
  `history_headings_keep_full_rulesets_and_team_results`, seat and paging
  cases, Android Java/DEX and the SQLite rollback flow above. In
  `CareerCheck`, verify different XP, score and matches leaders, bot
  filtering and weekly cutoff using disposable rows rolled back after
  the check. In `Test-TwoPads.ps1`, cycle the four alternative metrics,
  switch from XP to weekly, and open the first career record. Confirm
  its totals and history, then check a bot by name and return via Back.
  Prior host binaries and the old DEX cannot certify these changes.

### Personal bests and unfinished split sessions (December 22, development)

The old Windows split player can have shots and actions logged by
`FinishSplitCombatRun(true)` on exit without receiving match rewards.
Preserve these in Android's existing `run_action` table, linked by match
and owner even when no result was credited. Ignore identical retries,
reject conflicting receipts and keep uncredited runs out of the leaderboard.
The test archive has one uncredited `left` session with two players:
Ray misses and starts a reload, Nova jumps. Only their own actions should
follow either player through selective restore.

Retain Windows `BestScore` and `BestWave` even if earlier matches are
missing. The portable profile carries them under owner-specific settings;
Android reconstructs an additive `prior_bests` table at import. Lifetime
queries take the larger of each saved and observed peak. No additional
matches, payouts, weekly results or timestamps are inferred. The previous
ten transfer tables and database user version stay unchanged.

Recreate the portable and Java fixtures from this revision before checking
the SQLite queries. A fresh guest return is needed for the two ignored
`android_sqlite_round_trip` cases. The new fixture expects Nova's prior
8,000 and wave 23 to survive the guest match, with only 5,701 points of
recorded match score. Ray's new 103 beats his earlier 30. The returned
archive should contain five results and eight actions, three of those
actions from the unfinished match. This is not a migration of any live save.

### First launch, debrief and recovery (December 22, development only)

- A normal, installed GameData launch can offer the earlier Windows Lite copy
  route for an empty career. Detection checks directory metadata only. The
  older readers are invoked only on request. No first-run discovery on
  explicit data paths, the GL verifier or a resumed career. Full and selected
  copies use the existing preview, confirmation and separate import folder.
- The shared Rust action writer counts only complete batches per slot.
  Android collects final actions before the ten-column combat report (seven
  combat values plus shots, headshot kills, purchases). Rebuild the bridge,
  Rust library and Java together. The new fields replace two historical SQL
  queries per bot, not the timestamped action records. Result retry uses the
  same frozen roster and match ID. The ten portable tables do not change.
- Android stores typed pre-import preferences in private SQLite import_undo
  before the main transaction. That transaction removes the journal only
  after committing preferences. Rollback leaves the journal available for
  immediate recovery or the next app start. The journal is not exported.
  This handles interrupted imports, not a guarantee of crash recovery for
  an unfinished match. Keep the earlier release and the user's exports.
- The desktop link currently refers to the pre-conversion development
  launcher, not a registered installation. Do not install into the Git
  tree. After qualification, use a separate managed Windows Lite copy on
  D for the first conversion. Preserve the earlier launcher and profiles.
  For later upgrades use the same managed location so RustProfiles stays
  available. Re-check the actual shortcut, target version and running
  processes before a change. Run Installer/New-LiteDesktopShortcut.ps1
  with -Launcher, -ExpectedRelease (full UTC), -ReleaseManifest from the
  verified setup ZIP and -VerifyOnly. Only after a pass, repeat without
  -VerifyOnly and with -PreviousLauncher matching the live link. Verify
  desktop readback, including the working directory, icon and arguments.

Qualification is pending, not inherited. The 1bda4f9 peak2-host transcript
had 115 passing tests and two inconsistent legacy fixtures (comfort and
30 versus 30.25 damage). Keep the original failures and exercise both
against the matching disposable pre-conversion export. This does not
qualify later source changes. Rebuild the Rust *library* as well as the
Windows host, then run the action-writer tests, combat_report_keeps_seats_and_crew_separate
on both maps, first_launch_offers_an_explicit_copy_only_to_empty_careers,
earlier_windows_copy_matches_csharp_export_with_no_writes and the full
serial suite. Run Android PortableSQLite, CareerRollback (including a
P2 abort and retry), CareerCheck (settings recovery and pad navigation),
EffectsCheck finishMatches (terminal counts against actual drained events)
and the signed package and desktop installer checks on this revision.
The prior installed or emulator builds cannot verify the new fields.

### Conversion verification | 2026-12-27 UTC (not a release)

Local evidence below is relative to
`D:/LiteQA/Temp/rust-career-checks/sprites-1797875681897/qualify-37afa38-20261227T0357Z`.
No live careers were used. Do not ship the fixture APK, test executables,
directories, or career data.

- Revision `37afa38`: `core.log` passed 70/70, including both maps and
  seat/bot action counts. `host-fixture/host.log` passed 120 with the two
  Android SQLite guest cases **filtered**. The corrected disposable Windows
  export resolves the two earlier mismatches. `host-fixture/legacy.log`,
  `lite-rust-profile-restart/check.log` and `windows-imports.log` cover the
  older Windows reader/restart and full, selective and non-overwriting
  transfers. `host-fixture/post-java.log` passed three Java-to-Windows cases;
  host SQLite validation does not exercise an Android device.
- `gl-Lobby.log`, `gl-Bunker.log`, `gl-Colditz.log`: Intel Arc, verified
  menu restore/switch, two Bunker views including independent weapon wheel,
  and solo Colditz on the same revision. A 30-cap pacing check is not a
  sustained frame-rate measurement. Both Android ABIs passed the 39-name
  JNI header comparison. The rollback DEX is prepared, not guest-tested.
- `pair-73/test.log` matches 806 shared data files (166,141,121 bytes,
  nine scenes) against the actual signed dev73 reference. The Windows and
  Android version labels differ by design. `installed-layout.log` tested
  `Installer/Test-UnifiedLayout.ps1 -LayoutOnly` from `e6fa99c` with that
  Windows diagnostic executable. Both pre- and post-repair shortcut
  checks matched 809 files plus launcher; a false launcher hash was
  refused and repair/uninstall preserved the disposable career. No link
  written. This narrow check skips GL and is **not** a release test.
- `687d5ff`: `pads.log` passed 12 isolated simulated XInput cases. Start
  on a replacement controller requires a release first and cannot claim
  a connected seat or dismiss pause. Still test physical devices.
- `e468d6c`: idle lobby GL drawing is decoupled from 16 ms controller
  polling. Verify held-button suppression across activation/reconnect,
  text entry, alt-tab and idle rendering separately from scripted GL.
- `bb5e2fe`: `name-collision-old-host-path` reproduced an Android user
  named "profile 3" plus "PROFILE 3-2" causing a subsequent Windows export
  to fail only after seat 3 was used. New display suffixes disambiguate
  otherwise unnamed seats, not the farm ordering or the original ID.
  Run `imported_names_cannot_block_activating_and_exporting_empty_seats`
  and the full suite. Also repeat Test-ProfileRoundTrip with AndroidJar
  and a bare filename for its export. The old host failed that spelling.

The latest source must be rebuilt and retested. Use a new disposable
fixture, not the outputs above. Set ANDROID_HOME to the API 36 SDK for
the extracted-source test. Run the guest tests described above and both
returned-save cases before packaging. Check the signed candidate under
the coordinated phone rules. Preserve the desktop and the last qualified
release until the matching source, ZIPs and install all pass.

### Release gates

Do not promote this development build until full profile management,
full economy and card presentation, profile
input hardware checks, remaining UI, audio and display options, and prior career history
views are functional. Validate resulting saves, crash and recovery
paths, text rendering, performance, controllers, cold start, both graphics
backends and the deployed signed APK. Retain the existing app identities,
private signers and current release pairs. Compile checks are not Android
play tests. Package the full game and exact source only after qualification.
Earlier checkpoints below describe their own historical state.

### Verification record, 2026-12-20

The original Windows release is still the compatibility reference. Use
disposable directories as below. Do not use an installed profile to test.

```powershell
./RustShell/Test-ProfileRoundTrip.ps1 -Engine 'D:/path/to/isolated/DeathHandLiteTest.exe'
$exe = Join-Path $env:CARGO_TARGET_DIR 'debug/death-hand-lite-shell.exe'
./RustShell/Test-UnifiedHost.ps1 -Executable $exe -Case Bunker
./RustShell/Test-UnifiedHost.ps1 -Executable $exe -Case Colditz
./RustShell/Test-UnifiedHost.ps1 -Executable $exe -Case Lobby
```

The latest fixture includes a genuine PIN record from the reference engine
and two awards. Correct and wrong PIN checks pass. 55 shared host tests,
7 Windows binary tests, 1 legacy-reader compatibility test and 5 map,
match and pose integration tests passed. The two-seat match-end simulation
is independent of the early-exit GL verifier. The compatibility probe uses
synthetic scores around 1,193 XP. It is not a complete save round trip.

Desktop OpenGL on RTX 4060, 960x564, same debug binary across three checks:
`ae53d4d386ea9af9fc941de667d5042ac810c8789f9511d85987e1051e0344ce`.
The test refuses an adjacent legacy engine file. The results below are
scripted in-process inputs, not keyboard or controller hardware acceptance.

- Bunker split: eight shotgun poses, lens, 18 ADS/fire/lower/reload ticks,
  6 to 5 shells in each seat. The new plane sampling reconstructs world XY
  from each viewport's own pixel ray and depth. Only the surface atlas has
  three filtered mip levels. Four 5,250-sample horizontal contrast probes:
  1314, 1147, 1779, 1592, versus a 650 minimum. The previous visibly streaked
  rendering was below 350 on all four corresponding regions.
- Colditz solo: Webley 6 to 5, working HUD, shot receipt and pause frame.
- Lobby: selected Hardpoint, Brass Arcade, profiles 3 and 2 and 10 bots,
  submitted two independent shots, reloaded history from disk, retained
  settings, opened and returned from records, credits and patch history.
- Android: Java sources and test sources compiled. NDK 30.0.16248370 clang
  checked the bridge with the generated JNI header. Rust and C linked for API 26
  with no unresolved symbols. Verified 28 MainActivity exports per ABI.
  Debug-link SHA-256 (not APK hashes):
  arm64-v8a `a3ec7971bf35381dc85562e2746cc570fcb874d60b94d7854c438a084ddc32cc`,
  x86_64 `cf6ca8ec0cedd844e4b069a91c0271fb1d5132d85af06e35b00e7c8acd2f671f`.
  No signed candidate, installed Android run, audible playback, phone, physical
  gamepad or sustained frame-time claim for this checkpoint.

## Career conversion, 2026-12-20 (development, not a release)

Branch `codex/lite-rust-career`, based on `412fb5a`. Keep the Windows
desktop game and the private Android candidate on their separately
verified builds. The preconversion tag is still
`death-hand-lite-pre-rust-0.1.32`. This work does not alter existing saves.

- `RustShell/src/career.rs` is used by both platforms. It owns the
  score-to-XP rounding, healed and contact additions, Android achievement
  mask, and action serialization. Android still commits to its existing
  SQLite transactions, after applicable placement bonuses. Existing data,
  IDs and achievement bit positions are unchanged. No replacement of
  Windows achievements or global profile storage yet.
- Keep event-time UTC and simulation milliseconds separate. Actor 0 is P1,
  actor 1 is P2 in split, and bots begin at the human count. A row ends
  with LF. Split only on the first four tabs. Extra tabs are shot data.
  Android drains only complete records. A single oversized record grows the
  transfer buffer up to 1 MiB, then reports a failure without awarding a
  result based on partial history. Rerun CareerCheck against the next APK.
- The explicit Windows Rust host can now use `DHLITE_MATCH_RECEIPT` pointing
  at a **new file** in a disposable directory. The host creates it exclusively,
  never overwrites it, streams events, flushes on pause/end and writes seat
  and bot summaries on clean exit. Missing #end means incomplete. Verify
  matches exit early (#end ... left); do not count them as completed careers.
  XP here is the provisional in-match amount, not placement bonuses. Logs
  contain no profile ID or credentials and are not an import or save format.
  Without this opt-in setting, no diagnostic history is written to disk.
- `windows_profile.rs` is a conversion-only in-memory adapter for the six
  profile counters. It requires the expected owner and all six fields,
  rejects duplicates and corrupt data, saturates totals and preserves other
  fields, including bindings and class data. No writes to live profiles.

### Reproduce the compatibility probe

Use a disposable directory on D for TEMP, TMP and the Cargo target and
set DHLITE_MOBILE_DATA to the complete same-revision export. With Windows
PowerShell's .NET Framework installed, run from PowerShell 7.4+:

```powershell
./RustShell/Test-ProfileRoundTrip.ps1 -Engine 'D:/path/to/isolated/DeathHandLiteTest.exe'
```

The probe compiles a test-only Framework client. A first process calls the
stock engine to create two disposable profiles. Rust runs a split Bunker
match, logs two real trigger actions at 17 ms and 33 ms and reads back the
last event without an extra tick. **Synthetic** scores 101 and 103, 7 heal
XP and 3 contact XP put the profiles just below/above the level boundary.
Only copies are credited. A fresh stock process reads them back. Expected
1192/1194 XP, levels 1/2, kills 13/14, ten games each, aim mode hold.
The XP levels are read from the exported game data, not a new curve.

Before enabling career writes, still integrate the full Windows ledger,
unlocks, classes, bots, farm, PINs, settings and transactional multiple-owner
commit/recovery. Test saves across upgrades using old and new readers, not
just these six counters. Keep platform-specific save formats. The real
Windows menu and normal game still use C#; Android still uses Java for
platform UI and storage. This is not a completed Rust conversion.

### Checkpoint evidence

On 2026-12-20 the isolated checks above passed with the 412fb5a PC test
engine and its paired Android runtime data. 22 standalone plus 27 content
tests passed. The separate Windows fixture returned 1192/1194 XP and two
ordered shots at simulation 17/33 ms. On an NVIDIA RTX 4060 the opt-in GL
verifier passed Bunker solo and split, including the eight shotgun poses,
18 aim/fire/lower/reload-start ticks and independent shots (6 to 5 per
seat) in the final journal. Inspect surface sampling in the next render
pass: the floor and ceiling look streaked at the starting angle. These are
controlled verification runs, not completed matches, controller tests or
a performance benchmark. Java app and instrumentation sources compiled,
the JNI bridge passed the compiler against the generated Java header, and
the shared library and mobile adapter passed ARM64 Rust type checking.
This newer branch is not in the earlier signed phone APK. No new device,
Android runtime, or signed-release claim for this checkpoint.

## Earlier renderer checkpoint

2026-12-20 UTC. Development checkpoint on codex/lite-unified-rust, not a
release. [Last paired release and restore instructions](PRE_CONVERSION_ROLLBACK.md).
No new installer, APK, release number, device update or publication. Normal
Windows launch still selects the established game. No player data in tests.

## Why and what changed

Death Hand Lite uses its own engine. Windows already had a Rust launcher,
a C# game and portions of GPU rendering. Android already had a Rust match
and GLES renderer plus a Java host. Changing the language alone is not a
performance fix. This experiment removes the per-frame process handoff and
CPU bitmap transfer from a real match, not just from the menus.

- RustShell/src/world_renderer.rs: one world, actor, effects and first-person
  draw path. Desktop GL 3.3 and mobile GLES 3 supply their respective bindings
  and GLSL prefixes. Android/native/mobile.rs retains the application ABI.
  One viewport clear per seat, including the dead-player black screen.
- RustShell/src/simulation.rs: shared 60 Hz match ticks and two independent
  input queues. Carry taps to one tick, spread relative look over catch-up ticks,
  clear stale actions on pause. Guard invalid timing and bound stalls.
- RustShell/src/content.rs: read the real exported scene and rule files;
  preserve map-local art IDs when combining the multiplayer weapon banks.
  RustShell/src/unified.rs: opt-in first-person match without a C# child.
  Windows decodes PNGs once at load and uses GPU textures in play. Verification
  alone reads pixels back or waits for GPU completion. No save or career sink.
- Survival companions try unobstructed slots behind the original starting
  shoulders rather than blocking the first view. Player starts, world geometry
  and map data are unchanged. Blocked formations fall back to nearby placement.
- The shotgun's illustrated red-dot hip pose is kept. Smooth its size toward
  the straight-on drawing, then bring that sight to calibrated size around its
  center. Preserve the full-size aperture at normal aspect ratios, cover the
  lower edge in narrow views and do not mix two reticles. This is a two-pose
  transition, not new artwork. No change to spread, fire rate, aim or damage.
- Dry Dock split P2 showed a rifle plus a detached strip instead of the bot.
  Comparing frames with and without bot 9 isolated it. The texture coordinates
  passed the intended frame on the clipped sprite. Normalize the projection of
  camera-facing, constant-depth quads before clipping. Keep perspective for
  walls, floors, inclined surfaces and the rest of the environment.

## Reproduce (developer checkout)

Use the Windows MSVC Rust toolchain, existing locked Cargo dependencies and
a fresh, isolated scratch directory on D. Set TEMP, TMP, CARGO_HOME and
CARGO_TARGET_DIR to the project scratch/cache locations there. Set
DHLITE_MOBILE_DATA to the complete exported apk-assets directory, not the
APK or a live install. This run used ../Temp/flight72/build/apk-assets.
DHLITE_WINDOWS_REFERENCE_DIR points to a scratch folder containing the paired
Windows test engine's --lite-export-surfaces and --lite-export-wall-reference
outputs. Use the signed-off matched source and data, not a regenerated map.

```powershell
cargo test --manifest-path RustShell/Cargo.toml --locked --offline --features unified --lib --test unified_match --test mobile_arena --test windows_geometry -- --include-ignored --test-threads=1
# Run Test-ProfileRoundTrip.ps1 above for the binary tests that require disposable C# exports.
$exe = Join-Path $env:CARGO_TARGET_DIR 'debug/death-hand-lite-shell.exe'
$env:DHLITE_SHOTGUN = '1'
$env:DHLITE_SAMPLE_TURNS = '1'
& $exe --verify-rust-match $env:DHLITE_MOBILE_DATA bunker survival
& $exe --verify-rust-match $env:DHLITE_MOBILE_DATA bunker survival --split
& $exe --verify-rust-match $env:DHLITE_MOBILE_DATA colditz team --split
$env:DHLITE_CHECK_DOCK = '1'
& $exe --verify-rust-match $env:DHLITE_MOBILE_DATA dry_dock team --split
```

Check the exit status after each invocation. Set DHLITE_CAPTURE_BMP to a
new .bmp filename in scratch for each verification to preserve frames. Omit
the shotgun flag for maps/rules with no Bunker shotgun. The Dry Dock check
requires its specific fixture. For manual development only replace
--verify-rust-match with --rust-match. Select survival, competitive, dm, team,
search or hardpoint. The seven newer arenas accept only the four MP rules.
Keyboard/mouse or XInput solo, two assigned XInput slots for split. Pause
or Escape opens the pause menu. This is an isolated single match; leaving
the match ends the test and does not start a lobby.

## Results and limitations

- 51 Windows-host tests passed, none ignored in the explicit run. Includes
  simulated split disconnect/rejoin, mobile touch state, wave starts with one
  or three crew, combat, objectives, seat isolation, natural two-seat results,
  and Windows collision, door, ray and plane samples on both classic maps.
  Nine scene exports matched the existing mobile data byte-for-byte.
  The 80 combinations compare scripted initial ticks at two host cadences;
  they are not 80 complete matches or an independent C# behavior oracle.
- Android ARM64 and x86_64 Rust metadata type-checks passed using the Android
  sysroots and --emit metadata. Not an APK link, mobile GL run or device test.
- NVIDIA GeForce RTX 4060 Laptop GPU, 960x564 hidden Windows window, debug,
  20 warm-up and 120 rotating frames with a GPU wait each. Scripted match
  simulation plus world rendering and swap only. No full HUD, menu, audio,
  persistence, startup, sustained gameplay or equivalent release comparison.

| Match | Seats | Median ms | p95 ms |
| --- | ---: | ---: | ---: |
| Bunker survival | 1 | 0.88 | 1.50 |
| Bunker survival | 2 | 0.92 | 1.18 |
| Colditz team | 2 | 0.68 | 0.91 |
| Dry Dock team | 2 | 0.71 | 0.98 |

Each scene checked real GL readback, seat-specific movement of the camera,
ammo 6 to 5 on firing, peer ammo isolation, eight sampled shotgun poses
(0/30/49/50/60/75/90/100 percent), and a centered red core from 50% onward.
Dry Dock measured 6,175 torso and 0 detached-strip pixels. Local captures:
../Temp/unified-preflight/aim-{solo,split,castle,dock}-final.ads-NNN.bmp.
The old Windows --lite-optics-selftest passed both maps at 960 and 480 width.
Screenshots identify the size jump in the old transition, not a zeroing defect.

### Shotgun red-dot ADS: replacement and reproducible checks

The owner supplied a new Grok illustration on 2026-12-20. The unmodified
1254 x 1254 PNG in `Client/assets/weapons/red_dot/bunker_shotgun_ads_ai.png`
has SHA-256 `3FE2A4A353A1D6C1C42DC1A58DF097109B8734212DAB564115A07708C21DBED2`.
The previous art remains in the pre-conversion tag. This is not a rotation
or edit of the old ADS frame. Other guns, hip and iron artwork are unchanged.

Review the new red-dot pose directly behind the glass: level sight axis,
shortened visible top of the receiver, one support hand, shells on the left,
barrel naturally below the window, no painted dot. Compare to the existing
hip and iron-sight poses without replacing them. Check the transition both
ways and inspect the artwork in full-size and split views on both platforms.
The clear aperture spans 178 pixels vertically around (624.5,456).
`Client/RedDotSight.cs` exports the normalized anchor with the image. The
Android builder verifies the selected signed APK texture against the PC source
and checks all three exported numbers. Both renderers reserve at least 51%
of the viewport below the sight. If art changes, re-measure the opening.

`DHLITE_SHOTGUN` also compares the GL scene through the aperture with the
weapon pass disabled, checks for the receiver below it and drives 18 ticks
of aim, fire, release and reload initiation. These are visibility and input
checks, not proof of the artwork angle or a complete reload animation.
On 2026-12-20 the opt-in Windows verifier linked against the cached unified
dependencies passed Bunker survival solo and two-seat split on Intel Arc:
eight poses, clear glass probes and 18 input ticks per seat, 6 to 5 shells.
That preview used the supplied replacement with staged data, not a phone,
physical pad or career. The shipping PC path retains the existing game host.

## Before switching either release

1. Keep the existing platform save readers/writers as compatibility references.
   Windows --lite-save-selftest passed on the original isolated test engine:
   selective/full restore, PIN, history, conflicts and damaged-state handling.
   Android baseline evidence (not rerun): flight72/build/qa-CareerCheck.txt
   and qa-CareerCheck-saveTransfer-yes.txt. Schemas DeathHandLite.Windows.Save.1
   and DeathHandLite.Android.Save.1 and the current adapters are untouched.
   Before wiring any real save, round-trip old disposable profiles through the
   new match, restart, and verify each seat's events, XP, classes, PINs, farm,
   settings and timestamps with the old readers. Exercise interrupted writes,
   backup recovery, conflicts and import/export without touching real data.
2. Check remaining HUD, audio, full bindings, menu and profile flow. Verify all
   gameplay and animation differences against the existing Windows edition;
   the current Rust rules derive from Android. Check Windows content loading
   independently of Android packaging and retain the existing map exports.
3. Compare like-for-like release frame timings on crowded maps and split play.
   Check physical controllers, hotplug/resume and device GLES with the actual
   app. Preserve signer, version-forward upgrades and release/phone coordination.
   Only promote after package, matching-source, rollback and save gates pass.
