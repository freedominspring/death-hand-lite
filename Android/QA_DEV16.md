# Death Hand Lite for Android: 0.1.4-dev16

Private testing candidate, December 7, 2026. Reference: the offline Windows
Lite 0.1.3 fork at `ec7017bf8075f0b35abb3bf40493a468ce143589`. This is
not an update to the original game or a public release.

## What changed

- On adjustable settings, stick or D-pad left/right decreases/increases the
  value and keeps focus on that setting. A and touch still work. Settings
  actions such as opening Credits are not activated by sideways input.
- Look sensitivity follows the Windows 0.45 to 1.75 range. Y opens Controls
  from a menu, B returns to the originating row, and X opens or dismisses
  Status. These shortcuts do not steal the same buttons during play.
- In two-player survival, the second player starts beside the first in
  world space, relative to the actual spawn heading. Candidate positions
  must clear walls, doors, props and the other player. This corrects the
  fixed-axis placement that could obscure the second player's shoulder view.

## Checks and scope

| Check | Evidence |
| --- | --- |
| Profiles and records | Created a second named profile with the controller keypad. Opened a ranked profile, paged to an older run, and inspected the score and remaining points. PIN verification and save/reload also have app instrumentation. |
| Menus and loadouts | Tested both triggers and bumpers for section changes; X Status, Y Controls, correct return focus, changing and restoring a binding, primary/sidearm pickers, saved-class actions, help, credits and input hints. Left/right changed menu text between 100% and 105% while the same control retained focus. |
| Mining and inventory | Tested selecting and equipping a card serial, paging through the ledger, opening the player market, listing an owned miner for 1 GOLD using the pad, and opening its withdrawal dialog. These used disposable test accounts, not real saves. |
| Career instrumentation | Passed profiles, PIN, seat isolation, classes, duplicate run handling, awards, mining, fees, limited supply and database reopen in the offline guest. |
| Maps | Rust library and integration tests: 11 library, two arena, one Windows-reference geometry test. Both survival spawns tested against the reference lateral offset. Four solo map/mode combinations exercised in an Android 12 x86-64 emulator. |
| Split routing | Two independent virtual Android input devices. The initiating pad owned P1. P2 opened its scoreboard, cycled its throwable without changing P1's equipment HUD, and switched only its own shoulder camera. Removing the pads caused the expected disconnect pause. |
| Split navigation | Both maps loaded with two human seats in ordinary Zombies, competitive Zombies and Deathmatch: six of six combinations. Bunker DM and Colditz competitive had live gameplay captures. The four additional combinations were selected and started with pad input alone, including navigation from Pause to Main menu between matches. Each emitted a matching map/mode/seat record and a world buffer. Their immediate screenshots caught the loading screen, not rendered gameplay; these four are launch/navigation checks, not visual baselines or full matches. |
| Results | The instrumented human/bot result fixture passed Next, Previous, Standings, return and Continue by gamepad. The fixture exercises actual dialogs, not a full match played to time. No fatal exception or texture upload error was found in the captured app log. |
| Frame pacing | Short SurfaceFlinger samples: Bunker 126 intervals, median 16.46 ms, p95 20.35 ms, max 21.26 ms; Colditz 125 intervals, median 16.47 ms, p95 20.77 ms, max 33.41 ms. Not a sustained or physical-phone benchmark. |

## Source and verification

Runtime and source revision: `264d5496c72c5e7c80671dee998e9cb75627c2fb`.
Application: `com.melodiumhouse.deathhandlite`, versionCode 16. Installed
over dev15 in the disposable guest; no data clear. Development certificate
SHA-256: `199EB7E35AFE0DFA452FFE3E49D9972B8C10220BDD7AE439440AB88F90C1E623`.

| File | Bytes | SHA-256 |
| --- | ---: | --- |
| Signed candidate APK | 133629069 | `117DDC995CA3D1F273E143A7AB836311455213CB3D40E6BEDB93A440CFC3FA71` |
| Complete matching source ZIP | 724359263 | `308BF4AE69403D8CF3D5FBB6E8547CE79C568788ECCAE0E45991AAAA92EDC571` |

Built again in a separate directory from the extracted ZIP: all 416 APK
entries matched by name and SHA-256, including both ABIs and the 410 runtime
data files. This is payload equivalence, not identical signing/ZIP wrappers.
The independently signed rebuild's whole-file SHA-256 was
`B0ED4E154A9F170C43DBCE8BD4F256F1910107088694B4660986AB26213E4D75`.
The source archive inventories 1,779 build inputs and excludes signing keys,
credentials and real profiles. For build commands see `Android/README.md` in
that archive. QA evidence on the build machine is under
`D:/LiteQA/Temp/android-qa-dev16-isolated`.

The source ZIP contains the runner at build time. To replay the additional
pad-only split matrix, copy the companion `Android-Controller-QA.ps1`
over `Android/tests/Test-TwoPads.ps1` **in a disposable extracted test
checkout** before running `Android/Test-Emulator.ps1` with the career
instrumentation APK. The companion is test code, not an APK dependency.
SHA-256 of the companion as tested on Windows:
`EBDE6418736F58F921A84D93A8CB408AC8E8AE53835F5AE994FA90DCA4D83C38`.

## Still different or unverified

- Windows monitor selection and desktop window mode have no corresponding
  Android window operation. The phone layout adapts rather than reproducing
  the Windows screen pixel for pixel. Split-screen is two human seats.
- No physical Galaxy S22/two-Xbox run, Bluetooth interruption/reconnection
  test, sustained ARM64 frame pacing or thermal measurement. Virtual pads
  exercise the Android input stack but do not establish hardware compatibility.
- Some bot decision traces, persistent corpse presentation, lighting and
  transient effects still differ. The actual offline Windows store supports
  player-initiated trades; autonomous bot bidding is not a proven reference
  feature. No claim of complete game or screenshot parity.
- In `12b-split-colditz-p2-shoulder.png` the right reticle is clear, but
  the nearby teammate silhouette still overlaps the local shoulder avatar
  at initial spawn. Do not treat matching player spawn coordinates as proof
  that peer projection, scale and occlusion match the PC renderer.
