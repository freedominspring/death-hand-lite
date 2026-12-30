# Death Hand Lite: Android 0.1.4-dev7

Private Android candidate, December 7, 2026. Package
`com.melodiumhouse.deathhandlite`, version code 7, source
`f48f736d84ed43cfad047978640aef99a36b8831`. Comparison: offline
Windows Lite 0.1.3, `ec7017bf8075f0b35abb3bf40493a468ce143589`.
No changes to Windows, the original editions, the desktop shortcut or
their save locations. The Android app remains offline.

## Menus and controllers

- Compared the Windows main action list, six sections, results, bot
  settings and landscape action/details view to the Java implementation.
  Android uses real profile and map data, not screenshots of the PC menus.
  The APK supports narrow and wide layouts; the emulator was tested wide.
- Two OS-enumerated virtual USB gamepads, Android 12 x86-64: left bumper
  from Play to Settings, A into Controls, B out, right bumper to Play,
  stick selection of Split Screen and A into setup. Checked actual
  active-screen text between transitions.
- The final uninterrupted offline pass also navigated all six sections,
  selected Player Market from the farm action list, and reached leaderboard
  search and profiles before returning to split setup. The game rendered
  solo survival and solo DM on both maps plus two-seat Bunker DM and Colditz
  competitive. Logs matched all six scene/mode/seat combinations with no
  fatal Android exception. The earlier post-touch test sent A before the
  profile form opened; the final test waited for its first key to have focus.
- Reproduced a post-touch dialog bug: typing two different keys produced
  `aa`. After fixing actual Android focus, typed `ab` on the in-game
  keypad, submitted with Start, and set a four-digit Player 2 PIN without
  system keyboard input. Confirmed the saved profile and Remove PIN action.
- Started two-seat Bunker DM, held Player 2 Select for their scoreboard,
  used Start to pause, entered pause controls, backed to the pause menu,
  started Colditz competitive and verified controller loss paused it.
  Touch was used for some screen transitions; this is not an exhaustive
  controller-only test of every transaction, character, or field.
- In the unchanged, exporter-staged Windows reference two tests reported
  failures: shoulder section switching (MenuPresentationTests.cs:96) and
  the bot-v-bot duel-mode gate (DeathmatchPerceptionTests.cs:158). Its human
  bot ray/stance/tracking/plan test passed. Reported separately; no Windows
  fix or pixel-for-pixel equivalence is claimed.

## Match and persistence checks

- Both authored maps: eight Rust library tests passed including hidden vs
  visible contacts, retention, door closure mid-scan, sound estimates,
  patrol, defensive movement, crew targeting and authored world objects.
  Mobile integration passed spawn, movement, fire/reload, wall buys/doors,
  seat ownership and deathmatch respawn on each map.
- Bunker and Colditz scene SHA-256 remained identical to dev6. The
  Windows comparison matched 42,240 tile queries, 51,504 radius tests,
  12,978 rays and 151,200 floor/ceiling samples across 200 camera setups.
- Installed over dev6 with the same development signer. Guest SQL
  instrumentation passed profiles/PIN, independent seats, idempotent match
  rewards, achievements, mining, transaction fees, card supply and reload.
- A short sample of the game SurfaceView on a software-rendered Android
  emulator at 75% world scale (960x540) yielded 126 intervals on each
  map. Median / p95 / maximum were 16.56 / 19.06 / 51.28 ms on Bunker
  and 16.66 / 19.97 / 21.97 ms on Colditz. These are compositor presentation
  intervals over a short solo run, not sustained FPS or S22 measurements.
- Physical Galaxy S22, Bluetooth Xbox controller, thermal performance,
  four-seat play, complete secondary menu parity, bot markets, and all
  animated or lighting effects remain unqualified. No cloud synchronization
  or public Play Store/itch release is implied by a local cloud storage copy.

## Rebuild and delivery

Signer SHA-256: `199EB7E35AFE0DFA452FFE3E49D9972B8C10220BDD7AE439440AB88F90C1E623`.
Use Android/README.md and Android/Build.ps1 in the source ZIP; a developer
must supply their own signing configuration. Private keys and saves are not
in that ZIP.

| Artifact | Bytes | SHA-256 |
| --- | ---: | --- |
| Signed tested APK | 124616097 | 5153E37829A72E32B642C3EF11EDE963E11991F10EE0615592498415329CD82F |
| Source ZIP | 724322762 | 1441586BB0CB26CA616014D0333C787027CD57C182485D5F8F5E034B5A405ED5 |

The independent build from the extracted 1,774-input source archive
matched all 389 uncompressed APK entries, including the 383 runtime
entries, classes.dex and both native libraries. Signed ZIP wrappers
differ. The private release uses the actual guest-tested APK, not the
separately signed rebuild. For the older QA script in the source archive,
wait until the character `a` has focus in the profile keypad before
sending its first button press. This testing-only synchronization does
not change the implementation or any packaged bytes.
