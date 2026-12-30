# Android Lite 0.1.4-dev9: private qualification

December 7, 2026. Source 16f5d58280b405ef68d3a352953c2f20fc973afa.
Compared with offline Windows Lite 0.1.3 ec7017bf8075f0b35abb3bf40493a468ce143589.
APK identity com.melodiumhouse.deathhandlite, version code 9; same private
development signer, SHA-256 199EB7E35AFE0DFA452FFE3E49D9972B8C10220BDD7AE439440AB88F90C1E623.

| Check | Result |
| --- | --- |
| Android update and persistence | Installed dev8 then dev9 without clearing data in an offline Android 12 x86-64 emulator. Instrumentation passed profile/PIN, old button permutations, live pitch inversion/sensitivity, class isolation, career rewards, mining, marketplace accounting and save/reload. |
| Controller-only menus | Virtual USB gamepad entered Controls, rebound Jump from A to B and restored A; changed sections with LB/RB and LT/RT; opened DM primary/sidearm choices, searched the weekly standings and opened a player career. Used the character keypad plus Start to create a second profile, and numeric price pad to list an owned miner. Menu state asserted from Android UI trees. |
| Gameplay | Bunker and Colditz, solo survival and solo DM; Bunker two-seat DM and Colditz two-seat competitive Zombies. Rendered 3D surface 960x540 under 1280x720 HUD. Assigned pad pauses the match, disconnect pauses split. Screenshot 11 shows Player 2's scoreboard only; 11b shows Grenade 1 on the left and Molotov 0 on the right after P2 pressed RB. Some other transitions used touch. No fatal exception or failed map or GPU upload. |
| Inputs and lighting | Both authored-map traces cover contextual X, door purchase, stance and isolated item selection, including no substitute on empty. Calendar boundary and bot distribution tests passed. Static mesh day/night materials, room tints and flicker exercised on actual guest GLES; no Windows pixel-equivalence claim. |
| Regression | 10/10 Rust library tests, 2/2 mobile arena tests and 1/1 Windows reference integration. Geometry compared 42,240 tile queries, 51,504 collisions, 12,978 rays and 151,200 plane samples across 200 camera setups. |
| Pacing | Short solo emulator samples of 126 presentation intervals each, median/p95/max ms: Bunker 16.68/19.05/20.16; Colditz 16.48/19.31/23.16. Not a sustained performance test or Galaxy result. |

Evidence: D:/LiteQA/Temp/android-qa-dev9-isolated . Use
Android/Test-Emulator.ps1 and Android/tests/Test-TwoPads.ps1, privately
isolated ADB on port 5041 when other Android work shares the host.

| Artifact | Bytes | SHA-256 |
| --- | ---: | --- |
| Signed guest-tested APK | 133510039 | C9380384C2BD84801F36D67FB848CEBBD69BFA2C99FFB8240CCD641024DB279D |
| Matching source ZIP | 724338102 | 35DED890FFCFFD144326ACD27A728E66FABE3824F160BEFBA18A11416CDC0D8D |

Built from the independently extracted 1,777-input source package; 413/413
uncompressed APK entries match, including both native ABIs and all 407 runtime
inputs. The separately signed ZIP wrapper differs. Prior dev8 recoverable.
No original or Windows build replaced. Public publication, physical Galaxy
S22/two Xbox pads, Bluetooth reconnection and cloud sync not verified.
Dev9 does not yet include a self third-person camera. Secondary display and
accessibility options, effects, bot decision traces and physical checks remain
distinct from the verified menu paths above.
