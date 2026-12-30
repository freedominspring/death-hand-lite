# Death Hand Lite Android parity

## Status

### Android dev23: dialog access, deathmatch perception and shot impacts

The Android modal window now handles right-stick reading separately from action focus. Desktop's offline handle/character hash selects named deathmatch personalities. Real-map tests distinguish visible damage cues, hidden health, walls and sound estimates. Exact Windows AI random streams are not shared. The GLES renderer draws the original five-material, four-frame impact atlas at actual shot contacts, batched once per viewport. Qualify these changes on the full app and against the exported source, not just a successful build. Physical S22 and Bluetooth acceptance stays separate.

### Android dev21: focused descriptions, compact menus and split standings

The phone has the same six destinations and both native touch and controller operation. Operations, Profiles, Split and Settings retain their summaries in the compact single column. On the two-pane layout the right stick scrolls details independently from the focused action. Split HUD and standings are based on each separate seat's live record. Windows desktop monitor/window selection and Android display controls intentionally differ. Corpse timing, rotation and travel use the Windows four-way fall vocabulary; mobile chooses a heavy impact from fatal damage rather than a separate standing pre-death stagger state. Particle composition, exact cross-platform bot traces, and actual Galaxy S22/Bluetooth/thermal acceptance are not asserted by menu tests.

### Android dev20: acceptance ledger

| Area | Implementation and acceptance |
| --- | --- |
| Menus | Six desktop sections. Play, Profiles and Split show owner information. Records uses the same filtered population for rows and totals. Farm uses the payout implementation's eligible power and subsidy. Native Android layout and OS display settings are intentional platform adaptations. |
| Controllers | Pad-only action rail, binding editor, price/name entry, game HUD, split seat ownership and reverse-order reconnection. See Android/tests/Test-TwoPads.ps1 and versioned QA reports for exercised paths. |
| Maps and split performance | Canonical map export and 200 reference camera setups. Per-mesh GL vertex layouts; conservative billboard edge culling; reuse tile-based navigation fields, clear them on door changes. Test the actual two-seat workload rather than inferring framerate from unit timings. |
| Bodies and effects | Export map-specific corpse UVs and sizes; show only dead hostiles in survival. Windows has more complex impact-specific falls. Shared explosion art and per-camera short-range muzzle light, not an identical compositor or a lighting-quality guarantee. |
| Bots | Both authored maps have deterministic visibility, sound estimates, retained contacts, cover, courage, lanes, hesitation, scavenging, respawn and route tests. The implementations do not guarantee identical RNG sequences across Windows and Android. |
| Hardware | Android API 31 x86-64 guest and independent modeled pads are software checks. Galaxy S22 ARM64, Bluetooth hotplug with two actual Xbox controllers, phone audio and sustained thermal performance require physical testing. |

### Android dev19: Operations and profile presentation

The Windows six-section shell was exercised with actual input. The Android
wide layout now shows the real operator and career totals on Operations,
the two profile assignments in Split Screen, and separate selectable operators
with the profile record. The compact layout keeps all selectable actions.
Menus remain native Android controls and are not described as pixel-identical.

### Android dev18: controller reconnection and held navigation

Gameplay seats use saved Android input descriptors and still-connected IDs
before considering replacements. If both controllers are indistinguishable,
P1's Start identifies the owner. In menus and dialogs stick/hat repeat now
runs independently of how often a driver sends identical axis samples.
The regression registers the two virtual controllers in reverse order after
removing both and inspects the restored seat assignment.

### Android dev17: split peer framing and action timing

- Directional human and bot canvases follow Windows forward-depth height and
  pixel width, even when two tall viewports share one landscape display.
  Walls depth-test the original sprite; a nearby human partner contracts the
  shoulder boom without hiding the partner or moving gameplay bodies. That
  last comfort rule intentionally improves on the Windows spawn case.
- Authored directional images support timed reload, swing and throw motion
  with a fixed footline. Replays keep the action phase. A single batched draw
  adds ground contact shadows for players and deathmatch/survival bot allies.
- Bot courage and lane bias persist across deaths, visible targets can
  prompt short traversable flanks, and mistakes have tier-based probabilities
  and an explicit delay. This is not an assertion of identical bot traces.
- The controller matrix now requires textured pixels in both halves after
  loading, not merely a map-ready log and screenshot of the loading page.
  Physical Xbox/S22, broader particle/lighting and animation parity are open.

### Android dev16: lateral settings and partner placement

The [dev16 verification record](Android/QA_DEV16.md) distinguishes live
controller navigation, seeded career/results checks, and real-device work.
Use this record rather than treating the historical dev7 table as current.

- On Settings, left/right adjusts a value without leaving its row; selecting
  with A or touch still works. Pages or destructive actions do not activate
  on sideways input. Sensitivity follows the Windows 0.45-1.75 range.
- In survival, Player 2 now starts to the side of Player 1 at the authored
  heading and clearance, not on a fixed world axis. Coordinates for both maps
  are checked against the Windows lateral 0.55-unit first choice. This does
  not change deathmatch or the existing bot spawn logic.

### Android dev15: Windows menu shortcuts and focus

- In menus, Xbox Y opens the controller editor from the current section.
  Back returns to the originating section and row. Xbox X opens the last
  status notice; X, A or B dismisses it. Both shortcuts are menu-only.
- The virtual-pad regression checks operation and focus after returning.
  A Colditz smoke run can legitimately finish before the pause input; the
  test now recognizes the actual Play screen as a valid return destination.

### Android dev14: atmosphere, supported settings and bot scavenging

- Outdoor sky and the Colditz horizon haze now use the Windows day/night
  colors and camera pitch. They draw behind geometry in each viewport, with
  one static GPU quad per outdoor view; there is no rotating castle backdrop.
- Settings has separate split quality, an FPS/buffer diagnostic, reduce
  motion/shake, effects/voice mixing, and guard subtitles. Quality changes
  the world buffer, not the HUD. Audio and captions can be used independently.
  Three authored guard calls now accompany Colditz survival combat, with
  a shared interval to avoid overlapping lines.
- A deathmatch bot checks nearby visible primaries out of combat, weighs ammo
  supply and rifle preference, approaches before taking one, leaves its old
  weapon and keeps the sidearm. Its original class returns on respawn.
- Windows monitor choice and borderless/windowed presentation are OS-specific.
  This is not a claim that all Windows effects, barks, AI decisions or physical
  device behavior are identical. See the qualification record for actual tests.

### Android dev13: controller ownership and return navigation

- The physical controller that starts a split match owns Player 1. The other
  pad controls Player 2 even when Android enumerates the two in reverse.
  Touch-start preserves the previous assignment when both pads are available.
  The same initiating pad can play solo when multiple controllers are attached.
- Credits are accessible from Settings, Profiles, Pause and Play. Closing
  credits restores the parent and its focused row, or the paused match.
- The split test now checks actual virtual-device names, seat routing for
  scoreboard, throwable and camera, and screenshots. Older filenames with
  "p2" denoted the injected device, not proof that it owned the right viewport.
  Earlier checklist sections below are dated snapshots, not current results.

### Android dev12: records, collectibles and match results

- Open a specific run from a public career, including score, unspent points,
  wave (survival), date, kills and deaths. Histories are paginated rather than
  constructing an unbounded scroll view. The public GOLD ledger no longer
  truncates at the newest 200 rows; paging holds a stable high-water mark.
- Pick a card stack, then a serial, to equip, unequip, list, withdraw, or send it.
  These use the same transactional ownership checks as the player market.
- Results show each person's Windows elimination highlight and mark bot profiles.
  Next, previous, standings and continue share one focusable action list.
  Back from standings returns to the same person's results. Rematch remains available.
- An independent emulator-only fixture checks the actual result dialogs with
  gamepad events. It is not a production shortcut or a timed match-end test.

### Android dev11: shoulder framing, bot gunfire and secondary menus

- The viewer's own body now uses the Windows 54%-height cap, left-side
  placement, foot anchor and reticle clearance. Other bodies remain world-space.
  Third-person stride follows distance actually moved; directional walk/recoil
  shear keeps the feet planted. Kill cams retain stride and bot aim pitch.
- Deathmatch bots turn and pitch with limited acceleration, acquire an aim
  error held across frames, and fire actual spread rays into the map and the
  nearest body. Stances and intervening opponents matter. Weapon role now
  controls damage and cadence; automatics have bursts and pauses.
- Both menu and paused play have controller-navigable help. Support describes
  the offline Lite edition, not the PC server modes. Back leaves awards for
  match actions and returns from those actions to the same player's awards.
  FPS caps follow Windows' presets; Display refresh is Android's counterpart
  to Unlimited. Draws follow display callbacks rather than renderer sleeps.
- Two *human* seats are the implemented offline Windows Lite reference
  (Client/LiteSession.cs and the SplitScreen page), not four. Four seats
  are an expansion request, not a missing port of a working Windows feature.
- Outstanding differences include per-personality/level bot tactics, drop
  selection, nuanced shot recoil, full upper/lower body animation and dynamic
  atmosphere. A real Galaxy S22 and physical Xbox controllers still need testing.

### Android dev10: camera, pause and accessibility

Each living seat can switch view with D-pad Up; F5 and the View touch button
are single-player equivalents. The camera sweeps toward the Windows shoulder
offset, stops at live walls, doors and solid props, and falls back to first
person in tight spaces. Aim originates at the player; spectators and replays
remain first-person. Pause now leads directly to Controls, Settings and Exit;
Back returns to the page that opened Controls. Settings adds profile-specific
menu text sizing in 5% steps (100-135%) and optional controller hints.

Windows is the behavioral reference, not a promise of identical layouts.
Android supports two seats and ten remappable gameplay buttons. Four seats,
all Windows settings, complete character motion, atmospheric effects, bot
decision-trace parity and real Galaxy/Xbox qualification are not complete.

### Android dev9: Windows actions, not just matching labels

X now makes its use/reload decision from the actual target at the moment of the
press and keeps that choice while held. Default pad B toggles crouch; D-pad down
toggles prone. LB throws and RB selects grenade, Molotov or decoy. D-pad right
fits a wall-buy sight. Menus accept LT/RT as well as LB/RB. Older saved custom
button arrangements keep their bindings. Pause tuning changes the running seat.
Touch retains the stance cycle and gets a separate throwable selector.

GPU floors now select the authored day/night tile on the Windows clock.
Courtyard sun and bunker floor/ceiling attenuation, flicker and room accents
use the PC coefficients. This is not a complete sky, dynamic light or particle
port. Match seeds vary in play, are injectable in tests, and mixed DM bots
follow the Windows Christmas-week tier thresholds; explicit difficulty is
not replaced. First-person/local third-person switching, additional Windows
settings, full action and animation parity and real-device verification remain open.

### Android dev8 versus Windows Lite 0.1.3

Create a Class has a slot list, independent mode/profile selection, staged edits
and explicit Save & Equip. The deathmatch setup also exposes primary/sidearm
shortcuts. The farm exposes individual miners, listing/transfer/withdraw and a
controller number pad. The offline Windows store implements user-initiated trades
and a farm crew activation requirement; these are not proof of autonomous bot
market bidding. No new autonomous trader is implied by this port.

Split-screen and replay portray human jump height and authored eight-direction
stance/action art. Windows weapon groups are exported, not guessed by Android.
The phone layout is adaptive rather than pixel-identical. Two seats maximum;
advanced Windows display and input settings, motion/lighting and physical Xbox
and Galaxy testing remain open. See the latest QA record for tested routes.

### Android dev7 versus the offline Windows fork

The Play rail now follows the Windows Lite main action order (including
Credits), with its six touch-accessible sections and shoulder-button section
navigation. Survival, split, competitive and deathmatch have distinct setup
screens. Bot Setup keeps separate survival and deathmatch counts. Controls
and settings are accessible from a paused match. Android dialog windows
translate pad input independently of gameplay, including a local text keypad.
Windows fonts, scaling, some secondary pages/settings, four-seat support
and physical controller qualification are not asserted identical.

Historical baseline through dev7; the dated candidates above supersede these
rows. In particular, ledger browsing is no longer limited to recent entries,
both seats now have a shoulder camera, and bots gained burst fire and looting.

| Area | Implemented on Android | Still different or unverified |
| --- | --- | --- |
| World | Same DHS1 cells, materials, rooms, doors, facade meshes and spawn points; authored props and glass respond to gunfire, barrels can chain, both seats share breakage. Floor breaches use the three Windows damage frames and pay the repairing seat only. Survival ammo-box location, cost and stock rules come from Windows. | Window interiors, transient effects, material lighting, sky, geometry of some props and third-person presentation still differ. Grenade and blast behavior is not frame-identical. |
| Combat | Both arsenals in DM; survival shops, upgrades, optics including card-specific sights, ammo, armor, grenade/fire/decoy, sharded amulet, melee, stance and jump. Fixed-loadout respawn, drops and seat-specific skippable recent-history kill cams. | Historical kill cams sample actors, not every particle or inventory state. Stance/action animations and controller rebinding still differ. |
| Bots and competitive play | Solo/two seats; competitive remaining-points contest, own HUD/map, score, awards, deathmatch regen, Windows tier weights, LOS/range acquisition, visible duel retention, last-seen search, patrol, bounded gunfire estimates and withdraw/recover/peek behavior. Survivor revives/loot. | Not identical personality distributions across holidays, decision traces, animation or bot economy automation. No four-human viewport claim. |
| Input and display | Profile-specific swaps for eight gameplay buttons, dynamic heal chord, vertical tuning, Windows stick curve and ADS slowdown. Five Windows render scale choices, with full-resolution overlays. | Triggers, Start and Select are reserved; platform-specific bindings, windowed mode and all Windows display options are not replicated. Physical Xbox/S22 qualification outstanding. |
| Career and economy | Per-profile PIN, XP, mastery, saved classes, bot-filterable history, eight awards and results. Animated mining, cap/halving, proportional integer payouts, limited card issues, equipping, transfers and resale, ledger. | App-private SQLite is not a Windows save import. Farm ledger display is recent history; the underlying ledger is retained. Bot market policy and the range of management screens are not identical. |
| Qualification | Rust regression traces in both exported worlds, Android on-device instrumentation on emulator, signed ARM64/x86-64 APK and source packaging. | Emulator rendering is not S22 frame pacing or physical controller certification; no general Windows-versus-Android pixel or AI trace equivalence claimed. |

Parity maintenance: change the desktop content definition/export rather than
re-authoring room coordinates on mobile. Add a regression case for each
ported action on both maps, test two isolated players, then exercise the
actual menus and render path with networking off. Treat any unexplained
missing art, changed scene digest or unaccounted wallet unit as a failure.
Use a clean archive rebuild and compare uncompressed payloads before delivery.
Keep Windows packages and original game profiles untouched for Android-only builds.

The Android development APK now boots its own portable match runtime.
It does not yet meet Windows parity. See [Android build notes](Android/README.md).
The reference is the offline Rust-shell
Windows 0.1.3 candidate at `ec7017bf8075f0b35abb3bf40493a468ce143589`.
The Rust window uploads frames from the C# Windows engine. That engine
still renders the match and runs combat, bots, menus, saves and the farm.
Cross-compiling the window or installing the old Death Hand Android preview
cannot supply that engine. Do not reuse the original app's identity,
save directory, release files, or signing key.

## Portable work verified

- The Windows content loader and renderer export one DHS1 scene per map.
  The two 86 x 58 maps retain room identities, starting poses, cell materials,
  door footprints and Colditz's 821 world-positioned facade faces. Both
  fingerprints match the 0.1.3 reference in [RUST_SHELL.md](RUST_SHELL.md).
- Rust wall queries use those cells directly. The test compares every
  tile including the outer boundary, walking-radius samples, and wall hit
  point, depth, side and texture offset. It tests all doors closed, all
  open, and both alternating groups.
- Floor and ceiling queries compare world coordinates and texture selection
  at normal and ADS fields of view, indoors and across courtyard boundaries.
  A courtyard sample retains its floor when the ceiling is absent.
  Out-of-map samples are separate from sky and need the fallback-material
  pass. These are geometry/projection assertions, not pixel or FPS tests.
- Portable overlay logic hides touch controls when the first controller
  connects, keeps the manual toggle state while at least one is connected,
  and restores touch controls when the last disconnects. It is tested with
  simulated device counts, not Android input events or a physical Xbox pad.

| Test inputs | Bunker | Colditz |
| --- | ---: | ---: |
| Tile samples | 21,120 | 21,120 |
| Radius collision samples | 23,088 | 28,416 |
| Ray samples | 5,580 | 7,398 |
| Floor/ceiling projection samples | 37,800 | 113,400 |
| Camera setups | 50 | 150 |

On 2026-12-07, all six portable unit tests and the fixture comparisons
passed on Windows and in the Android 31 x86-64 emulator. The cross-build
linked and verified Android ELF test executables for x86-64 and ARM64
with NDK r30. ARM64 execution, physical touch/gamepad input, visuals,
frame pacing and actual APK install were not tested. The Windows Lite
engine self-test also passed on the changed source (profiles, points,
results, mining catch-up and achievements).

## Reproduce

Use PowerShell 7, Rust 1.99.0 MSVC, its locked Cargo dependencies, the
Windows C# compiler, SDK command-line and platform tools, JDK 17, and an
NDK with Android API 26 link support. Each command takes a fresh staging
directory; point the examples at verified D: storage. Cross-compilation
checks both official target libraries' hashes before extracting them and
does not install a toolchain globally.

```powershell
./RustShell/Test-AndroidGeometryParity.ps1 -StageDirectory D:/LiteQA/maps
./RustShell/Test-AndroidCrossCompile.ps1 -NdkRoot $NdkRoot -StageDirectory D:/LiteQA/cross
$emulator = @{
    SdkRoot = $SdkRoot
    JdkRoot = $JdkRoot
    NativeTestsDirectory = 'D:/LiteQA/cross'
    WindowsFixturesDirectory = 'D:/LiteQA/maps/fixtures'
    StageDirectory = 'D:/LiteQA/emulator'
}
./RustShell/Test-AndroidEmulatorParity.ps1 @emulator
```

The last command needs the SDK's Android 31 default x86_64 image and
available emulator ports 5572/5573. Use `-EmulatorPath` for a vetted emulator
in another SDK subfolder. It creates a fresh AVD and runs Rust test
executables in the guest. It installs no APK. ARM64 linkage is not a physical
device test. See the [Rust Android target](https://doc.rust-lang.org/rustc/platform-support/android.html)
and [NDK linking](https://developer.android.com/ndk/guides/other_build_systems)
documentation for toolchain details.

## APK acceptance checklist

1. Drive the first-person GLES renderer from the canonical geometry and
   camera. Compare images of both spawns, doors open and closed,
   courtyard to normal rooms, roof/ceiling boundaries and split viewports.
   Resolve atlas sampling, out-of-map materials, facade/wall contact and
   sprite depth, not just the positions exported to Rust.
2. Port the simulation and share rules instead of maintaining a separate
   mobile-only game. Feed the same fixed-tick action traces through both
   engines: movement, aim, reload, ammo consumption, damage and hit
   registration, waves, wall buys, match results and bot behavior. Test
   props and enemies separately; tile collision isn't all collision.
3. Match Windows menu actions and offline systems: profiles with optional
   PINs, bot controls, loadouts, competitive Zombies, Deathmatch, mining,
   leaderboards and achievements. Verify touch layouts at different aspect
   ratios, simultaneous look/fire, rebinds, save/reload, backgrounding, and
   two Xbox controllers in split-screen. No online service.
4. On the Galaxy S22, confirm clean offline installation, both maps and
   modes, audio, persistence, and stable frame pacing. Record x86-64
   emulator and ARM64 hardware results separately and honor the current
   physical-device release requirements.
5. Sign and verify a distinct Lite APK with all game data and complete
   matching source. Verify contents, source rebuild and hashes before
   copying them to cloud storage Releases. Keep the Windows candidate intact
   until a new release qualifies; don't mark hardware gaps as passed.
