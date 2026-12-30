# Death Hand Lite Android 0.1.4-dev6

Private development candidate, December 7, 2026. Android version code 6,
application ID `com.melodiumhouse.deathhandlite`. Game revision
`204a2f4cceefd008d2f8dbef63082aa8f50af9d1`. Windows reference:
`ec7017bf8075f0b35abb3bf40493a468ce143589`. No Windows install or original
edition was updated.

## Gameplay and geometry

- Eight Rust tests passed with both maps' freshly generated fixtures,
  including finding a real sight-blocking corner on each map. A deathmatch
  bot preferred a farther visible player to the nearer hidden one, incurred
  its tier's reaction delay before firing, and continued to move in combat.
  Revive/repair/purchase and team ownership logic are distinct; the tests
  checked that friendly crew did not acquire human survivors as targets.
- The map files remained byte-identical to dev5. Rust matched Windows over
  42,240 tile queries, 51,504 radius collision queries, 12,978 wall rays
  and 151,200 plane samples across 200 camera setups. The authored-map
  simulations also checked movement, ADS, fire, reload, purchases, funds,
  doors, environmental damage and deathmatch respawn.

## Android runtime

- Upgraded dev5 in place on an offline Android 31 x86-64 emulator; dev6
  launched with the existing signing identity. Instrumentation checked
  binding swaps, reserved Select, per-profile persistence/isolation, reset,
  recovery from malformed bindings, pitch direction, stick curve and ADS
  rate, in addition to career, PIN, duplicate rewards, mining and trading.
- Solo: both Bunker and Colditz loaded in survival and deathmatch. Used
  the settings, class, mining and card menus and returned from background.
- Two Android virtual USB gamepads: joined as separate profiles, launched
  Bunker deathmatch and Colditz competitive zombies. A screenshot shows
  pad 2's held Select scoreboard on its half only. Touch controls could be
  manually restored/hidden on solo hotplug. Removing the devices during
  split-screen produced the controller-loss pause dialog.
- Selected 75% world resolution on a 1280x720 guest. GL reported a 960x540
  buffer; the screenshots and Android HUD remained 1280x720. This reduces
  the world pixel count by 43.75%; it is not a measured FPS improvement.
  Seventeen screenshots were collected. No physical S22, two Bluetooth
  controllers, thermal run or physical frametime measurements were available.

## Remaining parity gaps

More work remains on Windows personality/cover/sound-investigation decisions,
broader bot economy automation, third-person animation and material lighting.
Eight gameplay buttons are remappable; the triggers and system navigation
are intentionally reserved. This candidate is not a public parity release.

## Release evidence

The matching source archive contains 1,772 hashed build inputs. A fresh
extracted source build reproduced every one of the 389 uncompressed APK
entries, including all 383 runtime payload entries and both ARM64/x86-64
libraries. Outer signed archives are not byte-identical; the candidate
is the one tested in the emulator. Signer SHA-256:
`199EB7E35AFE0DFA452FFE3E49D9972B8C10220BDD7AE439440AB88F90C1E623`.

| File | Bytes | SHA-256 |
| --- | ---: | --- |
| Tested APK | 124587425 | B379C9DB13947CB43342DDCE66339440BD467962B4A99D2EA38D701C2C1D8011 |
| Buildable source ZIP | 724311481 | D51B2A642AF5428D69BD95EE5D8A20539F48EC713110325AAACBDE74EE13E854 |
