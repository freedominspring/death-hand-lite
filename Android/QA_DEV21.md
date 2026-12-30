# Android Lite dev21 verification

December 7, 2026. Windows Lite reference: ec7017bf8075f0b35abb3bf40493a468ce143589. Android runtime: 2e0722b3acf2a55889e3efee35b1f45643f2c7b5. Private candidate, same development identity. No Windows or original installation changed.

## Player-facing checks

- All six sections: actual Windows captures alongside Android in the visual ZIP, under Review. Android uses an adaptive native layout, not the identical desktop layout.
- Operator and split summaries, banking/market records, highlighted action details, profile creation and PIN, class editing, bindings and Back navigation: actual offline emulator app and two virtual gamepads. Awards: next, previous, leaderboard, return and continue.
- At 568x360, held right-stick reached the operator's career kills without advancing the action selection, returned to Horde Survival, showed Player 2 in Split and opened Settings/Controls with Y. See QA/compact-*.xml and Android/compact-*.png. These are Android virtual input devices, not Bluetooth pads.
- Four solo and six two-seat map/mode combinations loaded and rendered. Two controllers assigned two profiles and restored those seats after reversed reconnection. Both views show independent points, kills and score. Select on P2 opens P2's standings. The competitive comparator is explicitly tested with different scores, points and deaths; no claim of a four-seat build.
- All 14 arena/library, two gameplay/pose and one map-oracle tests passed, including collisions, casts and floor samples over 200 Windows camera setups. Real world render A/B in a GLES3 pbuffer: toggling bodies changed 146 Bunker/20 Colditz pixels; toggling explosion textures changed 321/94. This isolated fixture and the full app captures are separate evidence.

## Timing

126 actual SurfaceFlinger present intervals per scene, short samples on the software-rendered x86-64 emulator with other build work running:

| Scene | Median ms | P95 ms | Max ms |
| --- | ---: | ---: | ---: |
| Bunker solo | 16.73 | 32.16 | 38.98 |
| Colditz solo | 15.78 | 31.12 | 35.29 |
| Bunker split | 17.71 | 34.70 | 40.60 |
| Colditz split | 20.43 | 37.78 | 61.26 |

This run was slower than dev20's Colditz split sample (17.44 / 30.94 ms). Workloads and host contention vary. Neither reading measures sustained Galaxy S22 performance.

## Rebuild and remaining differences

| Package | Bytes | SHA-256 |
| --- | ---: | --- |
| Signed APK | 134096668 | D557536CA9EC8928D1E66163B5622B6A7EFDED96B91E53E83CD901B7CAE663D3 |
| Matching source ZIP | 724403877 | A38FDE8B17E182C221C048DEFF6A30CCFD822F8C459C2A5AECB260C5813D3864 |

Extracted 1,791 inventoried inputs and rebuilt. All 426 APK entries matched individually including both ABIs; the signing/ZIP wrapper differs (rebuilt SHA-256 BE7F34756DBC95573BB9413982C74B93F67EB1273CBD2A78414EB7346A8E1C63). Development certificate SHA-256 199EB7E35AFE0DFA452FFE3E49D9972B8C10220BDD7AE439440AB88F90C1E623. App ID com.melodiumhouse.deathhandlite, version code 21. Use the QA scripts in the extracted source; the supplemental files are identical. No signing key or actual player saves included.

Known software differences at this revision: scrolling long dialog text, controller axis variants, bot preference for visible hit cues, material shot impacts and castle material shading. Toolbar size and physical display selection are platform adaptations. Physical S22, two real Xbox controllers, audio and thermal testing remain open. Local delivery hashes are not proof of cloud synchronization.
