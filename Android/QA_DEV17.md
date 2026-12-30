# Death Hand Lite Android 0.1.4-dev17: verification record

Private Android candidate, 2026-12-07. Reference: offline Windows Lite 0.1.3
at `ec7017bf8075f0b35abb3bf40493a468ce143589`. Neither Windows nor the
original editions were updated.

## Reference and acceptance

- **Spawn and visibility:** The unchanged Windows engine reproduced the
  oversized nearby teammate behind P2's own shoulder sprite in Colditz.
  The Android fix deliberately does not copy that obstruction. Distant peer
  size uses the Windows pixel-space width and forward-depth height. Neither
  player moves when a camera is shortened. The portable regression covers
  multiple distances/aspects and both starting positions.
- **Third-person motion:** Reload, melee and throw use phased motion on the
  isolated directional art, including in replay. The test checks planted feet,
  opposing side views and the return to rest. Contact shadows for players and
  bot teammates do not write depth or change targeting.
- **Deathmatch AI:** Tests on both authored maps cover personality-specific
  lanes and courage, checked flank routes, target retention, and holding fire
  during mistakes. Mistakes are scheduled rather than rolled every frame.
- **Reference tests:** The Windows isolated third-person fixture passed 384
  directional cells and its 852-frame suite. The Rust suites passed 12
  library tests, two arena integration tests and the Windows geometry
  comparison (200 camera setups). The two-camera screenshots use actual
  running games, not a reconstructed level. The Windows runner writes only
  to a newly created test-profile directory.
- **Menu conventions:** Play, Split Screen, Farm, Records, Profiles and
  Settings match the Windows sections. A selects, B backs out, X opens
  status, Y opens controls, bumpers/triggers change sections. Focus and
  in-row value adjustments are tested. A phone-sized presentation does not
  imply pixel-identical menus or desktop monitor controls.

## Build and reproducibility

The offline emulator installed dev17 over dev16 without a data clear.
Four solo runs (survival and deathmatch on each map) and all six two-seat
map/mode combinations loaded. The extra matrix required independently
textured viewports after loading. The Colditz live reticle is clear and
the oversized duplicate is gone; the teammate is visible when P1 walks in
front of P2. Bunker exposed a second, independent issue: P2's first-person
view can start against the ammo crate. This is not a clean visual pass for
Bunker; the next candidate must check the rotated crate footprint.

Career and awards instrumentation passed. Two OS-level virtual pads exercised
profiles/text entry, class editor, records, older runs, miner listing/price,
card serial/equip, pause settings and back navigation. The Show Touch choice
survived Home/resume. Removing both pads paused the match; reconnecting them
in original order resumed it, with P2's own scoreboard. This test did not
prove seat preservation after a reverse-order reconnect. Full evidence on D:
`Temp/android-qa-dev17-isolated`, Windows frames in `Temp/dev17-peer-reference-ready`,
side-by-side sheets in `Temp/dev17-peer-review`, relative to the Lite project parent.

| Item | Verified value |
| --- | --- |
| Runtime revision | `aaec60b93a1d0b8f7e8d05f354f0506bf76828fb` |
| Application | `com.melodiumhouse.deathhandlite`, versionCode 17 |
| Certificate SHA-256 | `199EB7E35AFE0DFA452FFE3E49D9972B8C10220BDD7AE439440AB88F90C1E623` |
| Tested APK | 133,657,741 bytes; `7A9AA92394C9321B26EF0F8F0DDE73DD6D57D025A31AF601C6547EED42BE9977` |
| Source ZIP | 724,370,052 bytes; `D3DCCD4A5CDFA299925F0FBBF3F216950F82D3DB63CD89A886FDEA21410476D6` |
| Independent rebuild | `4B1CD66BC60E1A6B12310E0018B95580B98C3ADD9710F2A89390D311951CF6BF` |

The archive was extracted into a new directory and built independently.
All 416 uncompressed APK entries matched by name and SHA-256, including
both ABIs and the 410 manifest-listed files. The outer signed ZIP bytes
differ; payloads do not. The source manifest inventories 1,781 inputs.
Follow `Android/README.md` from the source archive and provide your own
development signing configuration. No signing secrets or real saves ship.

For the additional controller tests, use the companion
`Android-Controller-QA.ps1` as `Android/tests/Test-TwoPads.ps1` in a
disposable extracted source tree, then run `Android/Test-Emulator.ps1`
with its career test APK and a disposable offline guest. The companion is
test-only. The Windows capture script takes the Windows Lite engine EXE
and a **new** output directory; it does not need a user's profile or save.

## Limits

- The x86-64 emulator uses Android 12, SwiftShader, two modeled input
  devices and airplane mode. ARM64 is packaged but was not executed on a
  Galaxy S22. Physical Bluetooth reconnect, simultaneous Xbox controllers
  and thermal/frame-pacing checks remain open.
- Directional motion is not an exact copy of all Windows body transforms or
  weapon-specific reload timing. Corpse rendering, scene lighting and
  transient effects still differ. The bot tests do not establish identical
  decisions in every match.
- This is offline Lite: separate PC display/monitor choices, network-only
  features of the original game and online accounts are not Android menu
  omissions. Two human seats are supported by the Windows Lite reference.
