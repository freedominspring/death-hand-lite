# Death Hand Lite Android 0.1.4-dev15: private candidate evidence

Tested December 7, 2026 against offline Windows Lite 0.1.3
(`ec7017bf8075f0b35abb3bf40493a468ce143589`). Runtime:
`632e5233d361443487c29082c6fb2fda96c85e08`. Repeatable QA runner:
`d0873c2904f98103c6be012dcf1dd2d90d32bc40` (test/docs differences only).
Prior private dev9 can be recovered on D:; no Windows or original installs changed.

| Check | Evidence |
| --- | --- |
| Identity and install | Signed, same application ID and development certificate as dev9; versionCode 15. Installed dev9, then dev15 over it in a clean Android 12 x86-64 guest with airplane mode on. |
| Menu navigation | Two OS-registered virtual gamepads. Tested X/status, Y/controls and return to highlighted Leaderboard row, A/B, shoulder and trigger sections, edit/restore a binding, accessibility, help, credits, and two-seat setup. |
| Secondary menus | Saved and discarded classes, selected primary and sidearm, selected a card serial and equipped it, inspected older ledger entries and run details, used an on-screen controller keypad to list an owned miner for 1 GOLD and create a second named profile. |
| Results | In the actual after-action UI, a human and bot had different highlights. Advanced, went back, opened standings, returned to the same participant, and continued to Play using gamepad input. This was a seeded result fixture, not a second full-length match. |
| Gameplay | Solo Zombies and solo Deathmatch on **both** maps. Two-seat Bunker Deathmatch and two-seat Colditz competitive Zombies. Each had its own focus, scoreboard, equipment and view. Virtual disconnect paused split. Several test setup transitions used touch. |
| Save and economy | App instrumentation checked PINs, independent accounts, exact-once run rewards, XP, class/equip isolation, mining, transfer fees, supply, and re-opened the saved database. Test accounts only. |
| Geometry and performance | 11 library tests, two mobile arena tests, one Windows-reference geometry test passed. Short Bunker emulator sample: 126 presentation intervals, median 16.77 ms, p95 19.06 ms. No comparable dev15 Colditz sample was captured. |

The first test incorrectly expected the physical RB name in a post-remapping
event log. The actual capture showed the left HUD stayed on Grenade while the
right changed to Molotov. The final runner compares HUD glyphs, validates both
assigned device names, and checks P2 camera/scoreboard events separately.
The complete rerun passed. Evidence folders on D:
`Temp/android-qa-dev15-isolated` (first run) and
`Temp/android-qa-dev15-verified` (passing rerun).

Signed QA APK: 133,612,685 bytes, SHA-256
`0821EDFAF7E7B3624103DAEA9509FAED9F140F6CB88CB8786FF580CB8C51A585`.
Independent rebuild from the original packaged runtime revision reproduced
all 416 APK entries, including all 410 runtime files and both ABIs; the
separately signed APK wrappers differ. The app is
`com.melodiumhouse.deathhandlite`, certificate SHA-256
`199EB7E35AFE0DFA452FFE3E49D9972B8C10220BDD7AE439440AB88F90C1E623`.

Matching release-source package, including the corrected QA runner:
724,358,189 bytes; SHA-256
`E9AC50F9B7B5F94B290C59984CAB94338CA2F66E9C1D31E9CC6E326EC33C0B85`.

Not certified: physical Galaxy S22 and two Xbox controllers, Bluetooth
reconnection, sustained performance, every blend of bot tactics, or identical
Windows lighting and animation. The split Colditz capture put the right
camera on the correct seat, but the other player's close starting position
partially obscured its view; this was tracked into dev16. No public release.
