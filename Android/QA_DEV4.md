# Death Hand Lite Android: 0.1.4-dev4 qualification

Development candidate, December 7, 2026. Not a full Windows-parity release.
Source: `ea4777c9ac11a4fe7685532cef2d6cddccd2b87f`.
Application ID: `com.melodiumhouse.deathhandlite`; version code 4.
Android 8+; OpenGL ES 3; ARM64 and x86-64.

| Artifact | Bytes | SHA-256 |
| --- | ---: | --- |
| Tested APK | 124111483 | A2ACA60E679874FC07BF14A70BD644D82506F91303D1FEA080DFA5506DEA6769 |
| Matching source ZIP | 724294608 | 34A46529ACD8FA0F0186C730771193942809AECE81DF8585980B21AD00C5FCC3 |

Development certificate SHA-256:
`199EB7E35AFE0DFA452FFE3E49D9972B8C10220BDD7AE439440AB88F90C1E623`.
The private signing key, real saves and previous game installs are not distributed.
An independent build from 1,768 archived source inputs matched every one of
the 372 runtime files and all 378 uncompressed APK entries, including the
manifest, bytecode and both native libraries. The outer signed archive is
not byte-reproducible; use the tested APK hash above.

## Completed checks

- Re-exported both maps from the Windows executable. Windows and portable
  Rust agreed on 42,240 tile queries, 51,504 radius collisions, 12,978
  wall rays and 151,200 floor/ceiling samples across 200 camera setups.
  Map fingerprints are unchanged from dev3. Required eight-direction
  atlases are verified for all 37 enemies and 24 player/weapon variants.
- Six portable unit tests passed. Both authored-map simulations exercised
  fire/reload, motion/ADS, independent seat input and funds, a door
  purchase, mode-specific healing, class optics, jump/stance, throwable
  inventory, melee, death drops, attacker replay, skip and respawn.
- An Android 31 x86-64 guest, with mobile data and Wi-Fi disabled, launched
  the old dev3 APK then accepted the signed dev4 update without uninstall.
  Tested classes, the farm/card shop, Bunker and Colditz survival, Colditz
  bot Deathmatch, fire, reload and background/foreground. Bunker visibly
  registered a kill, score, points and the first Zombies achievement.
- Separate Android instrumentation exercised two profiles, PIN checks,
  human/bot identity separation, duplicate match settlement, winner
  selection, miner affordability, proportional catch-up payouts, repeated
  catch-up, GOLD conservation, capped serials, exclusive equip, escrow,
  seller payment, duplicate purchase rejection, gifting, GOLD transfer and
  persistence after closing and reopening its isolated database.
- Windows Lite's existing profile, results, farm and achievement self-tests
  passed from a test directory, without changing the installed Windows game.
- Registered two independent USB gamepad devices using the Android guest's
  uinput tool, selected distinct local profiles, then launched two-seat
  Colditz Deathmatch and Competitive Zombies. Holding Select on the
  second device opened only the right viewport's leaderboard. Both seats
  stayed rendered; controller removal produced the expected pause dialog.
  These were simulated devices, not Bluetooth controllers.

## Limits

The portable match engine is not the entire Windows engine. The largest
unmatched areas are advanced bot decisions, environmental destruction and
repair, complete animation/lighting/audio presentation, and input/display
customization. Map parity measurements are not pixel parity or an FPS
benchmark. ARM64 is compiled and packaged; a physical Galaxy S22 and two
physical Xbox controllers were not present in the connected-device list.
Public release and claims of complete parity remain unqualified.
