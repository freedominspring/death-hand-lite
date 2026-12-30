# Android Lite dev20 verification

December 7, 2026. Offline Windows Lite 0.1.3 reference: ec7017bf8075f0b35abb3bf40493a468ce143589.
Private Android runtime: 246261a0503164efc9b61bc36d7b991737293a19.
Windows and the original editions have not been updated.

## Menus, controllers and gameplay

Installed over signed dev19 in an offline Android 12 x86-64 emulator, without clearing the previous installation.
Four solo configurations (survival and deathmatch on both maps) and six two-seat configurations (survival, competitive survival and deathmatch on both maps) reached live rendered play.
Two independent Android virtual input devices exercised the six main menu sections, rebinding and restore, held-stick repeat, profile name entry, operator choice, farm price entry, card equip, historical runs, split loadouts, P2 scoreboard, pause/resume and reverse-order reconnection. The awards test exercised next, previous, standings and continue.
Farm and Records screenshots were taken after checking the destination section. Read-only overview queries were tested against funded and expired fixtures, including eligible power, total score and kills. PIN, economy conservation, account isolation and app database reopen checks passed.

See the paired Windows/Android screenshots in the visual ZIP under Review and focus evidence under QA. Android has equivalent actions in adaptive layouts, not pixel-identical menus.

## Rendering and performance

All 14 Rust library tests, 2 arena integration tests and the Windows map-oracle test passed, including 200 camera setups across both maps.
Opening a door invalidates navigation caches; without tile changes, 50 two-seat stationary refreshes took 0.003 ms vs 8.816 ms with forced field reconstruction on Colditz (Bunker: 0.004 vs 3.881 ms). This is a CPU microbenchmark, not a frame time.

Independent GLES3 readback test: the installed APK loaded its own maps, placed actual waves, accepted shots, recorded a kill and drew the floor body. In a deathmatch fixture it consumed a real grenade and drew its explosion. On matched frozen frames, toggling only the body pass changed 99 pixels in Bunker and 25 in Colditz; toggling only the explosion textures changed 321 and 94. Captures are 384x216 offscreen game-renderer output with a subset of graphics bound to isolate the passes, not screenshots of the full HUD. The normal-match screenshots *are* from the full emulator app. The supplemental test files in the visual ZIP can be overlaid on the extracted source and rebuilt using Android/tests/Build-CareerCheck.ps1; use Android/Test-Emulator.ps1 -EffectsOnly with the resulting test companion.

| Actual presented intervals, 126 per scene | Median ms | P95 ms | Max ms |
| --- | ---: | ---: | ---: |
| Bunker solo | 16.62 | 19.08 | 23.54 |
| Colditz solo | 16.76 | 19.37 | 20.60 |
| Bunker split | 16.86 | 21.01 | 35.98 |
| Colditz split | 17.44 | 30.94 | 33.18 |

Source: SurfaceFlinger game layer, isolated guest using SwiftShader. Dev19 Colditz split was 25.18 ms median / 41.68 ms P95. These short observations are not an FPS guarantee or a controlled estimate of the contribution of each change.

## Artifact verification and limits

| Artifact | Bytes | SHA-256 |
| --- | ---: | --- |
| Signed APK | 134096668 | ED435977565A1AA03AAE80C915B0FB2415DB433FEC12DC37D81FCD551FBC35C1 |
| Complete matching Android source ZIP | 724393621 | BBDBCFF3D668137333CD60C7CEFA73EA98110CA4E1F63B37746F47B4E48509C7 |

The extracted archive had 1,789 inventoried inputs. A clean independent rebuild had the same 426 APK entries, matched individually by SHA-256, including 420 manifest entries and both ABIs. Signed wrapper bytes differed; the rebuilt outer SHA-256 was 6EC638762AC08FCCBAE440F3C40E63F3511609A1D052A7DFB14E9819E1357A3B. App ID com.melodiumhouse.deathhandlite, code 20; development certificate SHA-256 199EB7E35AFE0DFA452FFE3E49D9972B8C10220BDD7AE439440AB88F90C1E623.

Known differences include some context descriptions on the menu detail panel, desktop corpse motion/impact variants, full lighting composition and precise bot decisions. Real Galaxy S22 play, Bluetooth with two physical Xbox controllers, native ARM64 performance, audible output and sustained thermal testing remain open. No assertion of public publication or cloud sync.
