# Android Lite dev19: PC menu information and weapon-specific motion

Private offline candidate, December 7, 2026. Runtime revision
c7cd85f769a85337855ab190c840b0fc97d79f52; Windows reference
ec7017bf8075f0b35abb3bf40493a468ce143589. These changes target Android;
the Windows and original installations are unchanged.

## Compare the actual menus

| Windows section | Android acceptance check |
| --- | --- |
| Play | Show the active operator, map, level and career kills alongside playable modes. Reach status, controls and start-match actions without a touch. |
| Split Screen | Show both seats' profile and level. Start with two independent controllers and verify that a P2 action reaches only P2. |
| Farm | Navigate the inventory, serial card actions, ledger pages, price entry and player market using a pad. |
| Records | Reach a filtered leaderboard, open a career, page through earlier runs and return. |
| Profiles | Display XP, level, kills, best score, best wave and runs. Choose a different operator with the pad, see the selection, then restore the original. Touching a portrait also selects it. |
| Settings | Change and restore controls, display options and menu size; use Back without losing the selected row; leave a running game and resume it. |

On narrow layouts a controller user can reach the same character actions
as a touch user without needing the portrait panel. Android uses adaptive
controls and system display rather than copying the desktop window or
monitor picker. The two editions are not claimed to be pixel-identical.

## Game and input regressions

The camera and input changes tested in dev18 remain in this build.
The Rust renderer now reads the authored per-weapon reload phase from the
Android content exporter, the same function used by the reference game.
The checked Colditz values range from 0.62 (Webley) to 0.68 (Kar98k).
This affects local shoulder, other-player and replay presentation; it is
not a change to ammo, damage or reload duration.

The evidence bundle pairs screenshots from a running Windows Lite test
profile with actual Android emulator screenshots for both maps and all
six menu sections. The supplemental controller runner is test-only.

The dedicated menu pass used a fresh guest and two modeled gamepads. Its
Farm capture was taken only after the title and Player Market control were
present; an earlier transition frame was excluded. In the visual ZIP,
see [Play, Split and Farm](Review/menu-sections-1.png) and
[Records, Profiles and Settings](Review/menu-sections-2.png).
These are action and information comparisons: the PC Records overview also
shows aggregate counts, and the PC Farm dashboard groups balances, power and
block details differently. Android exposes records and ledger details through
their respective rows. The screenshots document the differences rather than
implying that the layouts or information density match.

## Remaining distinctions

Not physically tested: Galaxy S22 ARM64 runtime, Bluetooth pairing and
reverse-order reconnect of two real Xbox controllers, audio output,
prolonged frame pacing and thermal behavior. Emulator seats are independent
virtual devices, not physical controllers. Qualification here is private
and offline; locally verified cloud storage copies are not proof of cloud sync.

Desktop and Android still differ in parts of the body animation, corpses,
lighting and transient effects. Scripted both-map bot decisions are not a
proof of identical choices throughout arbitrary matches. No public release
or update of the Windows installation is implied by these checks.

## Observed results

The signed dev18 to dev19 update installed in an offline Android 12 x86-64
guest, without clearing app data. The regression loaded four solo map/mode
combinations and all six split combinations. The game log identified both
seats in each split match. P2 switched only its own equipment HUD and
camera. Both pads were removed and registered again in reverse order;
Start resumed with their original profiles and P2's scoreboard still worked.
Controller navigation selected Field Medic and restored Bunker Guard,
changed and restored bindings, listed a miner via the price pad, opened
an older ledger entry and career run, and navigated the post-match awards.
Career instrumentation passed profiles, PINs, seat isolation, duplicate
match handling, awards, mining, fees, limited supply and save/reopen.
The 12 Rust library tests, two arena tests and Windows geometry comparison
(200 camera setups) passed. No fatal exception or texture upload failure
was recorded in the gameplay run.

Short SurfaceFlinger samples during gameplay (126 presented intervals per
scene; SwiftShader on the build host, **not** a Galaxy S22 benchmark):

| Map and seats | Median ms | 95th percentile ms | Maximum ms |
| --- | ---: | ---: | ---: |
| Bunker solo | 15.44 | 23.45 | 37.63 |
| Colditz solo | 16.28 | 22.66 | 38.94 |
| Bunker split | 17.56 | 31.38 | 64.67 |
| Colditz split | 25.18 | 41.68 | 63.80 |

Colditz split was the slowest sample. These short observations do not
establish sustained 60 FPS. Real phone testing with both controllers and
a longer split-screen session is still an acceptance requirement.

| Artifact | Bytes | SHA-256 |
| --- | ---: | --- |
| Signed APK | 133657741 | BFA8E3A62550DC44E22A3988DF10FBF9299AF734AFED3C069B034EA81206DD35 |
| Complete matching source ZIP | 724383347 | 083968307E6770D8BA733C5E6FA3A715B6FA0D1C0BC8009528D7991002D07CC1 |

App ID com.melodiumhouse.deathhandlite; version code 19. Certificate
SHA-256: 199EB7E35AFE0DFA452FFE3E49D9972B8C10220BDD7AE439440AB88F90C1E623.

An independent clean build from the 1,787 inventoried source inputs
produced all 416 APK entries with identical names and SHA-256 hashes,
including the 410 manifest files and both ARM64 and x86-64 libraries.
The rebuilt signed APK's outer SHA-256 was
CEA3DFD55BB765F9D7378392648C4CD1BDAF05219C6AF2D3124E19AB0584183B.
ZIP and signing wrapper bytes vary; the entries matched. Use Android/README.md
from the source ZIP to rebuild. For the supplemental tests use the delivered
Android-Controller-QA.ps1 as Android/tests/Test-TwoPads.ps1 in that disposable
tree. Provide your own signing configuration; no private keys or real saves
are included. The game supports Android 8+ and OpenGL ES 3.
