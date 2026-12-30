# Android development build 0.1.4-dev3

- Targeted build: December 7, 2026, `70858ce553c0cacfec40b557a49c70700fa48d9d`.
- Application: `com.melodiumhouse.deathhandlite`, version code 3.
- APK SHA-256: `BB1DE56D4F0024852F61195C020C4CAD729E9486CA69D1CA00D8CD87345C3B77`.
- Source ZIP SHA-256: `5E8B9744C0E417732EDDA5A5EF799C66693E5D846791A14FD15AC21EFA31FC11`.
- Development certificate SHA-256:
  `199EB7E35AFE0DFA452FFE3E49D9972B8C10220BDD7AE439440AB88F90C1E623`.
- Development credentials stay outside Git and release copies. Do not use
  the development certificate for the original Android game.

See [the implementation and remaining parity work](README.md).

## Verification

- Clean Android 31 x86-64 emulator install with Wi-Fi and mobile data
  disabled. Main menu, both Zombies map starts and a Colditz bot Deathmatch
  start rendered. Bunker pistol: 12/96, fired to 11/96, reloaded to 12/95;
  held ADS showed the centered sight. Colditz touch: 6/42, 5/42 after fire,
  6/41 after reload. Colditz touch look/move and app background/foreground
  were separately exercised. After Action opened when the player died.
- The native fixture replay exercised firing, reload, movement,
  separate player-two input/points, closed-door purchase and deathmatch
  respawn on both Windows-authored maps. Windows engine self-test passed.
- The extracted source ZIP contained 1,763 tracked build inputs. A fresh
  rebuild matched all 127 recorded runtime entries byte for byte, including
  both native libraries. The signed outer APK has a different hash across
  builds. The delivered, tested APK uses the hash above.
- Package signature, bundle file hashes, 16 KiB ELF segment and APK
  alignment checks passed. No Galaxy phone was attached; no physical
  controller, ARM64 runtime, thorough menu parity or phone FPS claim.
