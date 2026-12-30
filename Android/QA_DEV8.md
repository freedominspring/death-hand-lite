# Android Lite 0.1.4-dev8: private qualification, 2026-12-07

Android code 8, com.melodiumhouse.deathhandlite. Tested commit
`46f5af6dc5c677b528fcec28bd160a1f6f63bcb3`; offline Windows 0.1.3 reference
`ec7017bf8075f0b35abb3bf40493a468ce143589`. Windows was not updated.

| Area | Evidence | Limits |
| --- | --- | --- |
| Menus | All six sections; shoulder-button navigation and Back; solo and split setup; DM primary and sidearm pickers; leaderboard week filter and opening an individual career using a pad. | Native Android controls, not a pixel-identical port. Not every submenu or binding combination exercised. |
| Classes | Create-a-class draft discarded on Back, and applied on Save & Equip; preferences isolated by profile, map, mode and slot. | Touch UI tests for save/discard, plus SQL/instrumentation; not a pad-only walkthrough of every edit. |
| Farm | Pad-only crew activation, miner purchase, owned miner actions, listing at 1 GOLD, cancel withdrawal, open Player Market; numeric pad + Start. | A QA-only guest fixture seeds score, not a shipped account or cheat. Player-to-player trade and scarcity accounting covered by separate database checks. No Windows offline autonomous bot trading demonstrated. |
| Profiles and split | Created the second profile as `ab` using distinct virtual-pad key selections, no system keyboard. Player 2 held Select: screenshot shows their board on right only. Removing pads paused the match. | Two OS-enumerated virtual USB gamepads, not physical Xbox pads. Some transitions used touch. |
| Maps | Solo survival and solo DM on Bunker and Colditz; two-seat Bunker DM and Colditz competitive Zombies. No fatal exception or texture upload failure in guest log. | Does not certify full art, bot, game rules, or control parity. |
| Motion and art | 24 additional atlases drawn from 192 Windows directional pose frames; Rust tests for pose selection, perception and authored map objects. Both maps' mobile integration and Windows geometry comparison passed. | Not a first-person/third-person camera equivalence test; lighting and animation comparisons remain open. |
| Offline update | Install over dev7 in an airplane-mode Android 12 x86_64 guest, career/profile/PIN/awards/economy replay instrumentation passed. | ARM64 library packaged; Galaxy S22, Bluetooth reconnect, two real Xbox pads and sustained thermal performance pending. |

Short solo measurements at a 960x540 software-rendered world target, 126
presentation intervals per map: Bunker median/p95/max 16.69/19.41/20.28 ms,
Colditz 16.65/19.61/21.28 ms. These are not hardware FPS claims.
Screenshots, UI trees, pacing JSON and app.log:
`D:/LiteQA/Temp/android-qa-dev8c-isolated`. Use
`Android/Test-Emulator.ps1` and `Android/tests/Test-TwoPads.ps1` with two
virtual inputs. An earlier host ADB connection loss was not counted as a pass;
the final run used a separate local ADB server on port 5041.

| Artifact | Bytes | SHA-256 |
| --- | ---: | --- |
| Tested signed APK | 133485463 | E50421441F76D4FA13EEB1A172991D4EA8CD584F89768CACC504102D6DDD0139 |
| Matching source archive | 724331268 | 995BC785B0F01B39AC24673340D0F3BA6826DD4D93263618099768A1F239DFFE |

Development signer SHA-256: 199EB7E35AFE0DFA452FFE3E49D9972B8C10220BDD7AE439440AB88F90C1E623.
The independent extracted-source rebuild matched all 413 uncompressed APK
entries (407 runtime inputs; both ABIs and classes.dex). The signed ZIP
wrapper need not be byte-identical. The source archive has 1,776 inputs;
see Android/README.md for build dependencies. No signing key or real save
is included. Prior dev7 retained. Private local cloud storage delivery is not
cloud sync verification or public release.
