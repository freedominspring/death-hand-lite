# Android Lite dev23: controls, bot perception and hit feedback

Private development build; December 7, 2026. Reference: offline Windows Lite 0.1.3 at ec7017bf8075f0b35abb3bf40493a468ce143589. This did not change either original edition or the Windows installation.

## Changes

- The right stick reads long modal text without moving the selected button. Releasing the stick, losing focus, closing a dialog or losing the device stops repetition. Right-stick lookup supports centered Z/RZ or RX/RY pairs instead of assuming a single driver layout.
- Five Deathmatch bot personalities now use the Windows-style identity hash, differing interest in sound and skill-linked hearing. A visible hit reaction can influence target choice; unseen health is not a free targeting signal. The holiday newcomer remains a distinct case.
- Shots now use the Windows four-stage, five-material impact sheet for characters, walls, props and glass. Rendering batches effects and limits their lifetime and total count. It does not award extra damage or points.

## Evidence

- Installed the signed APK over dev21 on a disposable offline Android 31 x86-64 guest. Four solo and six two-seat Bunker/Colditz map/mode combinations rendered. See QA/guest-app.log in Android-Visual-QA.zip.
- All six sections navigable. Controller-only actions included changing/restoring a binding, choosing an operator, equipping a card, listing a miner, reading historical ledger and run entries, creating a profile, changing loadouts, scoreboard, awards and returning. Disconnecting both virtual controllers paused split play; returning in reverse order restored the original seats. Compact-screen and per-seat evidence is included.
- Actual modal: synthetic right-stick motion held, centered and reversed against an overflowing Android dialog; focus remained on Close and A dismissed it. The alternate axis-pair selection was checked in instrumentation, not on a physical controller.
- 14 library tests, 2 arena/pose tests, and 1 map oracle passed; 200 Windows camera setups. GLES3 controlled screenshots changing only the effect texture: Bunker body 146, blast 321, hit 380 changed pixels; Colditz body 20, blast 94, hit 6. These are visibility checks, not pixel equality to Windows.

| Short emulator scene (126 intervals each) | Median ms | 95th ms | Maximum ms |
| --- | ---: | ---: | ---: |
| Bunker solo | 16.87 | 33.44 | 298.58 |
| Colditz solo | 16.85 | 32.75 | 368.21 |
| Bunker split | 17.10 | 32.51 | 37.01 |
| Colditz split | 18.06 | 35.10 | 51.35 |

The solo samples contained large stalls. These observations on software rendering with host build activity are not sustained phone timings.

## Reproduction and boundaries

App ID com.melodiumhouse.deathhandlite, version code 23, development certificate SHA-256 199EB7E35AFE0DFA452FFE3E49D9972B8C10220BDD7AE439440AB88F90C1E623. Follow Android/README.md in the source ZIP. No private key or personal saves included.

| File | Bytes | SHA-256 |
| --- | ---: | --- |
| Signed, emulator-tested APK | 134199132 | 81619C31A8D49A2AE8B12F75C5DD3072010C9B68A68CB061C9ACB93434818585 |
| Rebuildable source | 724408743 | 386645AF259DC80DC25F8EDABA5CAFA904568A192678F9B27965DD558D974FA6 |

The extracted, inventoried source at 9ef4d8617fcf047c4bf672d174d7679d607f980d rebuilt all 427 APK entries identically (421 runtime inputs; 1,791 source files). Its signed wrapper SHA-256 was 7C1EEBF579CE525773D3F6B8CB1FD3EA1A1FE07F8FC0BEFFD55B3E534F089042. The primary build recorded HEAD at the end of compilation, e59aa6b097bba85284e07b86d1a1c012bf3e6cbb. The sole Git difference is Android/QA_DEV21.md; no runtime code, resources or build scripts differ.

Not yet equivalent at this revision: controller hotplug while entering text, courtyard material shading/crops, exact Windows menu presentation, desktop keyboard controls and the full range of movement/animation behavior. Real S22, two Bluetooth Xbox pads, audible output and sustained thermal testing remain unverified. A local cloud storage copy is not proof of cloud sync.
