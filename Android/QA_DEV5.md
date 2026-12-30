# Death Hand Lite Android 0.1.4-dev5 qualification

Offline candidate, December 7, 2026. Version code 5, application ID
`com.melodiumhouse.deathhandlite`. Matching game source:
`a36fccb90c2a61d075aacaeed6ed38939c6b0e50`. The Windows game, original
installs and save formats were not changed.

## What was checked

- Both map files have the same SHA-256 as dev4. Fresh Windows reference
  output agreed with Rust on 42,240 tile queries, 51,504 radius collision
  queries, 12,978 wall rays and 151,200 floor/ceiling samples across 200
  camera setups. These measurements test geometry, not pixel equivalence.
- Read the actual map exports: Bunker has 99 props, 70 damageable,
  eight wall windows and 16 repairable floor breaches. Colditz has
  23 props, 19 damageable, six windows and 15 breaches. Placement and
  HP come from desktop definitions, not hand-positioned mobile copies.
- Portable regression tests passed on both maps for local funds, door
  opening, fire, reload, spawn, movement, independent seat controls,
  deathmatch respawn and loadout. A new targeted test shot authored
  windows and checked the wall remained solid, tested barrel removal
  and duplicate damage, cracked/broken prop frames when defined,
  successful and unaffordable ammo purchases, repair rewards at full HP,
  no repair XP/score, and the deathmatch interaction exclusions.
- The GLES 3 client was installed over dev4 on an
  Android 31 x86-64 emulator with Wi-Fi and mobile data disabled. Device
  instrumentation passed for profiles, PIN, seat isolation, duplicate
  match settlement, awards, mining, fees, supply and save/reload.
  The automated smoke run rendered Bunker and Colditz survival, Colditz
  deathmatch, and exercised class/farm/card menus, firing, ADS, reload
  and returning to the app. The Bunker screenshot shows the ammo-case
  price prompt; the Colditz screenshot shows the courtyard and Webley.

## Rebuild and package evidence

The source ZIP was made from 1,769 tracked inputs at the game commit and
its archived files were checked against individual SHA-256 hashes.
An independent build in a fresh extracted directory matched all 383
runtime payload files and all 389 uncompressed APK entries, including
bytecode, manifest, and both native libraries. The outer signed archives
are not byte-identical. The published candidate is the emulator-tested one.

| Package | Bytes | SHA-256 |
| --- | ---: | --- |
| Tested APK | 124566945 | ECB4038EF73424EB3C796EECB573724454BAEB40A8B3A236B311F7E3C3BC8B6E |
| Source ZIP | 724302213 | 32A01CCAC52D7909F7D4D2D0328F45A549BD84C33EBD173A281F41E42F53E890 |

The existing development signer fingerprint is
`199EB7E35AFE0DFA452FFE3E49D9972B8C10220BDD7AE439440AB88F90C1E623`.
No private signing material is included.

## Limits

This is not a full-parity or hardware-performance certification. No
physical Galaxy S22, Bluetooth latency or thermal benchmark was tested.
The dev5 seat-specific environmental checks used the Rust engine, not two
physical controllers. Dev4's two virtual-controller result is historical.
Bot tactics, input customization, window interiors, effects, lighting and
third-person presentation still differ from Windows. See ANDROID_PARITY.md.
