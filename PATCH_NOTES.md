# Windows Lite 0.1.39+20261230T021239Z / Android Lite 0.1.39-dev79+20261230T021239Z

Created 2026-12-30T02:12:39Z. Controller prompts, character art and Windows transitions.

- Windows retains the Xbox button art and keyboard/mouse prompts from the
  preceding candidate. Moving between the lobby, a match, results and the
  profile chooser now reuses the same window and graphics context. The map
  and mode stay visible during loading without adding a timer. The
  selected display mode is reapplied only when the placement changes.
  Clicks work immediately after returning to the lobby or opening pause,
  even if the pointer has not moved since the previous screen.
- Both platforms: load the selected crew member's actual character sheets,
  including the melee pose for bots. Each facing is sampled inside its own
  frame. A missing pose falls back to one complete operator rather than
  showing fragments of several people from the original pose sheet.
- No changes to profile formats, save locations, scoring or Android menus.

# Windows Lite 0.1.38+20261228T031749Z / Android Lite 0.1.38-dev78+20261228T031749Z

Created 2026-12-28T03:17:49Z. Windows input prompts.

- Windows: the lobby and menus use the original Xbox button, stick and trigger art
  when a controller connects. With no controller, see labeled keycaps, arrows and
  mouse-button art. The controls editor previews the bindings being edited.
- Corrected the left stick click label (the original image said RS), matched
  the face button sizes and made the Menu and View symbols easier to read.
- The Controls footer also accepts mouse clicks on Select, Cancel and the
  category keys. Profile and search-result page prompts are clickable.
- In play, low ammo shows the assigned reload key (default R) or shared Xbox
  action (default X). Doors, pickups and purchases take priority. No reload
  instruction while sprinting, reloading, spectating or out of reserve ammo.
- Each seat uses its own bindings for actions, air support and spectating. The
  weapon wheel shows the assigned page and cancel buttons.
- Android: paired data and build stamp. Existing touch and controller presentation
  retained. No changes to profile formats, campaign progress or combat balance.

# Windows Lite 0.1.37+20261227T205747Z / Android Lite 0.1.37-dev77+20261227T205747Z

Created 2026-12-27T20:57:47Z. Map selection, Windows interface and offline multiplayer.

- Both: Zombies teammates budget their own points for reachable doors,
  wall guns, ammunition, upgrades, eligible red dots, Quick Reload, the
  mystery box and powered traps. They can switch on power and open routes
  for the team. Purchases use the same prices and cooldowns as player
  purchases. Upgrades require two seconds at the correct panel.
- Both: Wounded Colditz teammates can channel the amulet in a lull,
  spending energy and giving up firing time just like a player. No spell
  in Bunker or competitive multiplayer. Spectating shows the bot's own
  sight, ammunition, upgrade and healing state.
- Both: Team Deathmatch bots move toward shared lanes when they have no
  contact and no longer chase their teammates' gunfire.
- Both: Zombies bots investigate short-lived reports and gunfire, then
  split into reachable search sectors, preferring unchecked rooms and
  broken barricades. They weigh sustained firepower, ammunition, distance
  and existing upgrades before spending. They cannot track hidden enemies.
- Both: A Zombies teammate repeatedly peeking the same corner without
  firing can break off and take a short, collision-checked detour. Bodies
  that already overlap can separate without teleporting through cover.
- Both: Empty weapons trigger a search through the bot's actual inventory,
  including mystery box rewards. Bots prefer loaded guns, retain upgrades,
  and receive the same wave refill as players on every owned weapon.
  Starting a rescue cancels an unfinished two-second upgrade. Ammo drops
  replenish carried weapons by the same rules as human pickups. With no
  rounds left bots can defend themselves with the player's knife reach,
  damage and cooldown, without earning gun XP for knife kills.
- Both: In Zombies and Search and Destroy, cycle living teammates with
  Fire (next) and Use (previous), or RT and the jump button on a pad.
  Touch shows Prev and Next. Each split-screen seat has its own selection.
  HUD, weapon and radar follow that operator without changing personal
  progress, match records or the normal respawn kill cam.
- Both: Report a bug and Suggest an improvement open an editable email
  to joseph@melodiumhouse.com from Settings or Pause. Also available on
  Android's main menu. Only the issue template, platform and version
  are filled in. No automatic sending, logs, profiles or attachments.
- Windows: audio gives priority to fresh combat events under load,
  retries temporary playback errors once, and drops queued audio when
  pausing or switching away. A quieter shot no longer masks a louder
  shot in the same short interval. Reconnecting a controller with a
  squeezed trigger requires releasing it before firing or aiming.
- Windows: split-screen Start and Play Again check for two controllers
  before starting a match and after each profile PIN. A missing pad
  no longer starts a paused match or creates an unwanted history entry.
  If the mail app cannot open, press A, Enter or Back to return to the
  same menu item without leaving Pause.
- Both editions show the playable floor plan for all nine multiplayer
  maps. Dry Dock through Brass Arcade use their own lanes and cover
  instead of a landmark illustration. Survival and Competitive Zombies
  still offer only Bunker and Colditz. Android split setup shows the map too.
- Windows: on Map press A or Enter, or click the map, to browse the
  larger floor plans. The active map is marked. Confirm to switch;
  Back cancels. Left/right on the setup row still changes maps directly.
- Windows: mixed-case menu type, contextual setting descriptions and
  controller or keyboard actions in profiles, saves, records, the farm,
  card album, reading panels and results. Menu keypad Enter works during
  selection without taking over keyboard binding capture.
- Small gaps between binding and leaderboard rows no longer trigger a
  selection. No changes to level geometry, unlock rules or save formats.
- Windows: passing through Competitive Zombies no longer changes a solo
  match to split-screen. Explicit two-controller choices are retained.
  Radar now labels Search sites, shows the attackers' case and the UAV
  sweep, distinguishes aircraft and numbered hills, and shows a crosshair
  and the assigned confirm/cancel buttons for airstrikes.
- Both: multiplayer bots respect intact cover when spotting and firing,
  route around props and avoid spawning inside them. Depleted weapons
  no longer replace usable ones. Empty-magazine bot reloads are logged.
- Both: bot helicopter deployments and kills now appear in the pilot's
  timestamped match history. Scoring and damage are unchanged.
- Both: a new Search round clears the previous bodies, tracers, blasts,
  sounds and notices without resetting career or match totals. Android
  cancels held wall purchases on pause and input resets, even if the
  game was suspended before another frame could draw.

# Windows Lite 0.1.36+20261227T163600Z / Android Lite 0.1.36-dev76+20261227T163600Z

Created 2026-12-27T16:36:00Z. Windows controls and purchase safety.

- In solo games, tap Tab for the map or hold it for standings, just
  like the controller View button. M still shows standings. Custom
  bindings follow the same rules. Use P again to resume from Pause.
- Number pad 1-6 selects weapon slots even with a remapped number row.
- Quick clicks and action keys survive the gap between frames. Switching
  windows no longer treats held buttons as new commands on return.
- Pausing, changing focus or losing a controller during a wall upgrade
  no longer counts as a request to spend points on ammunition.
- Aim defaults to Toggle on fresh Windows settings, as before conversion.
  Existing Hold and Toggle preferences still apply.
- Select and Back on the pause footer now accept clicks. Empty XInput
  slots are checked less frequently; connected pads still update each frame.
- No save format, price, weapon balance or Android interface changes.

# Windows Lite 0.1.35+20261227T081708Z / Android Lite 0.1.35-dev75+20261227T081708Z

Created 2026-12-27T08:17:08Z. Private Windows presentation repair.

- Windows: correct the texture and lighting interpolation that made walls
  slide and darken with distance. Filter fine wall detail in motion. Smooth
  between valid walking positions without predicting through obstacles.
- Restore Play, Split Screen, Farm, Records, Profiles and Settings as
  dedicated tabs. Switch with LB/RB, Page Up/Down, Tab or mouse. Return
  to the selected player after editing a class without keeping PIN access.
- Browse maps and operators using the actual game art. Check achievements
  from Records or Profiles. Find Saves under Profiles and What's New
  below Credits in Settings. Back from Play defaults to staying in-game.
- Restore controller prompts and held vertical navigation. No repeated
  confirmation, purchase or weapon change from a held menu button.
- Choose Auto, Keyboard (solo), or a preferred XInput pad under Settings
  or Create a Class. Split resolves controller preferences before filling
  available seats, and never assigns one pad to both players.
- Restore trigger and Q/E tab switching alongside LB/RB, Y for controls,
  and X or F1 for status. Shortcuts respect protected profiles and stay
  out of text entry, binding capture and active dialogs.
- Restore the per-profile Text Size (100-135%) and Controller Hints
  settings in Windows. Scale the lobby and pause menus separately from
  gameplay resolution, and wrap longer pages of notes, help and records.
  Older saves recover these preferences when the original values exist.
  Scroll long reading pages with the right stick in the lobby or pause
  menu. Deflected sticks must return to neutral before they can scroll.
- No new save format, changes to map layouts or Android controls. The
  Android companion retains its own menus and GLES presentation.

# Windows Lite 0.1.34+20261227T051500Z / Android Lite 0.1.34-dev74+20261227T051500Z

Created 2026-12-27T05:15:00Z. Private unified-engine candidate.

- Windows now plays directly in the Rust game, using the same authored map
  exports, combat simulation and world renderer as Android. No external
  game server or separate C# gameplay process. Choose a solo game or two
  assigned controllers for split screen.
- On first Windows launch, bring over your earlier Lite profiles, or open
  Saves and import them later. Earlier originals are never overwritten.
  Each Windows copy keeps its own careers. Switch career reopens another.
- Export one .dhlsave for both updated platforms. Choose all profiles for
  the shared farm or import selected players without transferring shared
  assets. Full Android restore replaces the current local careers: export
  them first. This is a snapshot, not a sync or a merge. Keep older saves.
- Control layouts and history follow their owner after transfers. Fixed a
  naming collision with reserved profile slots and a relative export path.
  Reconnect a replacement controller deliberately with Start. The Windows
  lobby no longer has to draw continuously to detect controller presses.
- The same bot identity now drives its class, avatar, rescue behavior and
  replay poses when the squad rotates. A wounded rescuer no longer turns
  repeatedly between a casualty and a visible threat near cover in Colditz.
- Both platforms use one mining clock. Idle time before installing the first
  active rig cannot produce credit. Adding a second active rig preserves
  progress; moving the clock back cannot pay the same block again.
- Windows supports --gpu-info without loading a level or touching profiles.

# Windows Lite 0.1.33+20261220T185933Z / Android Lite 0.1.33-dev73+20261220T185933Z

Created 2026-12-20T18:59:33Z. Looking straight through the shotgun sight.

- The Bunker shotgun now has a new, level red-dot aiming pose in survival and
  multiplayer. The barrel sits below the window and the live dot stays on target.
- The sight grows into position as the shotgun is raised. Narrow split views
  keep the stock on screen. Hip-fire, reload and iron-sight art are unchanged.
- Android: improved clipping of characters at the edge of a viewport and
  placement of survival companions near the starting players.
- No changes to weapon balance, save formats or profile locations. The Windows
  Rust-only match is still a developer preview, not the career game.

# Windows Lite 0.1.32+20261217T220923Z / Android Lite 0.1.32-dev72+20261217T220923Z

Created 2026-12-17T22:09:23Z. Sound recovery during extended play.

- Windows keeps track of busy audio channels until the driver actually releases
  them. Retries run on the audio worker, not on the gameplay or menu thread.
  Under device pressure, one older voice can give way to the next sound.
- Windows also uses elapsed time for clip expiry and records a short, rate-limited
  driver error log in diagnostics/audio-recovery.txt if the folder is writable.
  No microphone, audio recordings or profile data are collected.
- Android retries stalled sample loads and replaces an unresponsive effects pool
  after repeated failures. Short bursts, pauses and player mute settings are
  respected. Delayed callbacks from the previous pool are ignored.
- No changes to save data, controls, weapon balance or the sound library.

# Windows Lite 0.1.31+20261217T190455Z / Android Lite 0.1.31-dev71+20261217T190455Z

Created 2026-12-17T19:04:55Z. Weapon wheel and sight continuity.

- Tap the controller's weapon swap button (default Y) to cycle on release.
  Hold for 250 ms to open your own wheel without pausing the match. Point
  either stick, then release swap to equip. Center the stick or press B
  to cancel. Use the bumpers for additional pages of eight carried weapons.
  Each player sees their own ammo. Quick Y+B still heals in Colditz.
  Keyboard, mouse and on-screen swap controls retain direct switching.
- The shotgun now preserves its held receiver and iron sight throughout
  reload. The equipped version keeps the same AI-illustrated red-dot body
  and side shells; new AI hand poses move independently of that receiver.
  An aimed shotgun view derived from the unmodified gun and equipped art
  keeps a transparent aperture around the gameplay reticle.
- Fourteen Armory weapons now render complete aimed cells instead of a
  second pistol-sight layer. Bunker and Colditz optics use matched AI
  housing shapes and finishes in first person, including staged reloads.
  Scoped rifles, the Beacon, ballistics, unlocks and saves are unchanged.
- Corrected the Windows engine version label. Both clients use the same
  atlas descriptors exported from the Windows weapon catalog.

# Windows Lite 0.1.30+20261217T154133Z / Android Lite 0.1.30-dev70+20261217T154133Z

Created 2026-12-17T15:41:33Z. Integrated red-dot hip illustrations.

- Replaced the separate first-person hip overlay with 25 AI-illustrated
  weapon-and-sight poses referenced to the original no-optic game sprites.
  Five Bunker guns, four Colditz guns, fourteen shared Armory guns and both
  colored starter pistol skins use the same artwork on Windows and Android.
- Rejected a forward-mounted UMP image. The new sight sits toward the rear of
  the receiver. The shotgun's sight is part of the painted gun rather than a
  second independent layer, including when firing.
- Each cell records a lens and muzzle position. Sway, kick, pump, the animated
  flash and traces use the same pose. Raising the weapon tracks that lens,
  with a lower-edge guard to keep the arms grounded until the ADS handoff.
  The existing precision ADS views, staged reload drawings with their fitted
  optics, world sprites and no-optic views are retained.
- No loadout, unlock, firing, accuracy, ammunition, balance or save changes.
  Scopes and the Beacon keep their dedicated sights.
- Art provenance: new transparent bitmap atlas produced from AI edits of
  Lite's unmodified weapon art; packed into the original cell dimensions.
  SHA-256: 062D3C92FFE34AF062B896BC2D266CF1FF428329CFB44DB38700F5F0BAFF1C6B.
  IntegratedHip.cs is the canonical layout; the Android exporter emits it
  alongside the seven older per-weapon mount poses for the reload path.

# Windows Lite 0.1.29+20261217T114719Z / Android Lite 0.1.29-dev69+20261217T114719Z

Created 2026-12-17T11:47:19Z. Follow-up to the first-person sight refit.

- A firing or reload animation could lower the AK-47 or shotgun receiver past
  the viewport edge. Keep the mounted sight and weapon together by bounding
  the whole pose against the current player's viewport, including narrow views.
  Apply the correction before drawing the hand, muzzle effects and traces.
  No change to damage, timing, equipment, aim point or full ADS artwork.
- Use the same minimum red-dot radius for Armory and original weapons on
  Android. The bright center no longer falls between pixels in small views.
- Check visible lens pixels on reload as well as the gun body. The Android
  graphics test now joins the map and Armory rules just as the app does,
  without introducing a blank record. No changes to maps or saves.

# Windows Lite 0.1.28+20261216T070129Z / Android Lite 0.1.28-dev68+20261216T070129Z

Created 2026-12-16T07:01:29Z. First-person red-dot artwork.

- Refitted sights on all 23 compatible weapons. The original hip, firing
  and reload art now sets the size, tilt and position of the sight instead
  of applying one offset across the armory. Includes the Thompson's separate
  flash and reload frames and keeps each pistol finish visible.
- The lens has a smaller bright center and softer glow. Contact shading
  anchors the sight to the original sprite. Neither the aim point nor the
  existing ADS artwork, scoped views, accuracy, unlocks or stats changed.
- Both renderers use the same 96 authored pose fits. The Android armory now
  respects the sight angle including in narrow split-screen views.
- Removed stray pieces of the static left glove underneath the animated
  hand in the two armory reload poses. Windows prepares each sheet once;
  Android packages the same cleaned layers, avoiding an extra draw per pose.
- Added a Windows pose check at both viewport widths, a 34-cell glove
  regression and expanded installed Android hip, ADS and reload checks.

# Windows Lite 0.1.27+20261215T181421Z / Android Lite 0.1.27-dev67+20261215T181421Z

Created 2026-12-15T18:14:21Z. Air patrols and first pick.

- Search and Destroy: the living human attacker has eight seconds for the
  first pickup. Watch the Use prompt for the countdown. One bot holds nearby
  or takes an escort post instead of rushing onto the case. The timer does
  not delay a recovery after a drop, a defuse, or an all-bot attack.
- A and B have stepped hazard bases, recessed displays, status lights, vents,
  corner hardware and a flashing armed indicator. Gold and mint still mark
  the sites. Reach, cover and the Hardpoint floor overlay are unchanged.
- Helicopters patrol open ground, turn near roofs and other aircraft and check
  intervening cover, not just the tile beneath the target. Take shelter during
  the warning to evade the pass. A missed attack no longer hits an unwarned
  bystander or plays a giant explosion. Friendly units remain protected.
- A single exposed target per pass replaces area damage. Reduced falloff keeps
  a sustained patrol dangerous outside: up to 42 per hit, 16 passes, 1.35s
  apart and 1,500 health. Airstrikes keep their separate area effect.
- Both editions render the same new tapered aircraft with swept glass, engine
  housings, skid supports, animated rotors, tail light and tracking lamp.
  No save or map migration required.

# Windows Lite 0.1.26+20261215T061046Z / Android Lite 0.1.26-dev66+20261215T061046Z

Created 2026-12-15T06:10:46Z. Objective play, teammates and spectator feedback.

- Search and Destroy starts with one visible case at the attacking team's
  deployment. Approach and use Interact to take it. Attackers can follow
  the map marker. Dropping the carrier leaves the case for a teammate.
- Choose A or B. The marked stations are visible in the world. Stay in
  position and use Interact to start a 2-second plant. Defenders have a
  3-second disarm. Moving away or taking damage interrupts the action.
  The planted site is public; defenders do not track a hidden carrier.
- Bots divide retrieval, escort, site coverage and disarm duties. Separated
  approach and guard positions let teammates cover more than one lane.
- Hardpoint paints the capture area on the floor. Mint means neutral,
  amber contested, red and blue show the controlling team. The floor
  follows the active hill and respects walls and split-screen views.
- Recent multiplayer eliminations name both participants and mark bots.
  The scoring player's own view gets a large red YOU KILLED confirmation.
- Eliminated Search teammates watch survivors instead of a kill replay.
  Zombies observers get smoother turns and follow the watched teammate's
  action sounds. Switching views doesn't transfer control or inventory.
- Zombies allies check actual movement progress, commit to short detours
  around obstructions and reconsider stale targets. Normal collision,
  sight and resource checks still apply. Hurt allies finish turning to face
  a distant visible Colditz threat before backing away. Supply runs finish
  closer to the chosen approach point, without extending purchase range.
  No guarantee of perfect routing
  in every crowd or of a win in every round.
- Both editions keep existing profiles. No Bunker or Colditz layout edits.

# Windows Lite 0.1.25+20261214T171503Z / Android Lite 0.1.25-dev64+20261214T171503Z

Created 2026-12-14T17:15:03Z. What's New: one offline release history.

- Open What's New below Credits from the main menu, profiles, settings
  or pause. The same timeline on Windows and Android includes the notes
  for both editions, starting with the latest update.
- Scroll with a stick, D-pad, keyboard, mouse wheel or touch. Jump to
  an older or newer entry with the shoulder buttons or on-screen controls.
  Back returns to the menu you came from without resuming a paused match.
- The history travels with the game. No network, account, permission,
  save conversion or extra download is required.

# Windows Lite 0.1.24+20261214T022946Z / Android Lite 0.1.24-dev63+20261214T022946Z

Created 2026-12-14T02:29:46Z. Offline Zombies crew and multiplayer helicopter.

- Both maps: bots use fresh visibility to acquire, retain and fire. Closed
  doors, wall corners, solid props and near-target obstructions stop shots;
  Colditz guards also recheck cover. A nearer hostile can intercept a shot.
  Turning and reaction take time. A remembered contact lasts at most 1.35 s
  without updates, and an impact gives a direction, not a tracked target.
- Crew consider escape lanes, nearby visible threats, reloading teammates,
  injured allies and sight-breaking cover. Use reachable rescue paths and
  one rescuer per casualty. Patrol more open routes, spread out, and give
  lone Colditz crew a rotating sector. No map, save or career format change.
- Paid ammunition-box fallback on both builds. Windows consumes a real
  single backup from the class and uses perk-adjusted reload time. No
  free replacement on respawn. Never fire faster than the equipped item.
- Multiplayer helicopter: 1,500 health instead of 540, sixteen pulses over
  approximately 21.65 s (was four over 5.9 s), 6.5 range and 42 peak effect.
  Existing score threshold, friendly protection, roofs and destruction remain.
- Regression checks: --lite-horde-start-selftest, --lite-streak-selftest,
  --lite-crew-trial (LITE_TRIAL_MOVING=1 for moving player, LITE_TRIAL_TRACE=1
  for diagnostics), Rust exported-map tests including crew_respects_dynamic_cover_and_rescue_routes.
  These lane tests modify only disposable fixtures, never the shipped maps.

# Windows Lite 0.1.23+20261213T183922Z / Android Lite 0.1.23-dev62+20261213T183922Z

Created 2026-12-13 18:39:22 UTC. In-match multiplayer standings.

- Windows and Android now label both teams and show RED LEADS, BLUE LEADS
  or TIED during a match. Team Deathmatch counts eliminations (including
  bots), Search and Destroy counts rounds won even after sides switch,
  and Hardpoint counts whole hill points independently of current control.
- Free for All names the leader and shows kills. Equal kills use the same
  deaths and points tie-breaks as results. An exact tie has no arbitrary winner.
- Every split viewport shows the same match totals with its own team
  identification. Windows separates the timer, XP bar, minimap and round
  status, including a score during the respawn blackout. Android reserves
  space for touch, map and pause and moves the clock below scores when narrow.
- Regression checks cover red/blue/tie changes, bots, solo/split placement,
  objective totals vs kills, and actual Android overlay text. No balance,
  save, map, bot AI or survival changes. The separate Search and Destroy
  and Zombies crew requests in NEXT_UPDATE.md are still queued.

# Windows Lite 0.1.22+20261213T142836Z / Android Lite 0.1.22-dev61+20261213T142836Z

Created 2026-12-13 14:28:36 UTC. Offline save safety, fair placement and match resets.
Windows and Android remain separate save formats. No edits to Bunker or
Colditz geometry, no new permissions and no changes to the original editions.

- Windows now checks the backup when the primary career store is missing,
  empty, null, unreadable or has the wrong structure. It stops writes if
  neither existing copy is viable instead of rotating an empty career over
  the backup. Recovery cannot reconstruct a previously lost backup.
- Android transfers move off the UI thread, stream table data via private
  staging and preserve numeric preference types, per-profile audio and shake
  settings. Imported settings refresh without restarting. Career schema 3
  adds rule, team, outcome, headshots and purchases to new match rows;
  legacy details stay unknown. Crew events use the actual participant slot.
- Free-for-all uses kills, fewer deaths, then score for standings and rewards.
  Tied leaders no longer get a larger reward by alphabetical order. Team
  wins avoid duplicated wording. Competitive survival still uses balance.
- Seven additional arenas use more reachable, dispersed free-for-all starts,
  separate from the team setup. Search keeps attackers together, defenders
  split coverage and escorts help screen the approach. Surviving bots lose
  their round streak credit on reset.
- Horde crew use their actual survival weapon damage with range-adjusted
  pellets instead of a discounted PvP roll. They still need sight, aim,
  ammunition and reloads. Armor caps at 200; a full wearer leaves the drop.
- Android clears pending throws and stale movement / camera effects on death
  or round reset. Smart Use skips unusable ammo. Wide split-view wall signs
  retain their proportions with margin. The HUD shows armor and four stages
  of damage glass below 72 HP, clipped per seat.
- Regressions include corrupt Windows stores, real exported rule files,
  selective Android settings, pre-schema-3 rows, overlapping drops, throw
  cancellation, round resets, the sixth Bunker panel and a controlled
  Deathmatch health-bar sightline. Controlled scenes are not phone tests.

# Windows Lite 0.1.21+20261213T073642Z / Android Lite 0.1.21-dev60+20261213T073642Z

Created 2026-12-13 07:36:42 UTC. Paired offline update. No profile migration,
map geometry changes, new permissions, network features or changes to the
original Death Hand installations.

- Touch: a held Fire button repeats semi-automatic shots on the existing
  weapon cooldown. It does not repeat menu actions, cancel reload repeatedly,
  or carry the held trigger to a swapped weapon. Lifting, cancelling, losing
  control or hiding the overlay clears touch fire. Larger Fire and ADS targets
  use nearest-button priority. Pad and mouse semiautomatics remain tap-based.
- Horde: crew can prioritize a visible threat next to another survivor and
  avoid duplicating effort against a weak target an ally already covers.
  Immediate self-defense takes priority. No vision through walls, extra
  damage, hidden supply or HP bonus.
- Hardpoint: two of each three bot roles favor rotations and holding the hill;
  the rest screen. Roles change with hill rotation. Close contacts, damage
  and the need to recover can still interrupt a rotation.
- Helicopters: one shared 34-piece low-poly model, stepped canopy, engine pods,
  skids, spinning main and tail rotors. A nine-cell open patch, spacing from
  active craft and height above the roofs replace the low indoor fallback.
  No damage through closed roofs. Human streaks are kept if airspace is full.
  Hull health is 540 instead of 120. Hostile aircraft show a health bar.
- Enemy health bars stay closer to the visible viewport at close range, gain
  a minimum apparent size at range and a contrasting rim near the reticle.
  Mobile uses camera pitch and zoom and still checks occlusion per viewer.
- Full UTC release labels are checked by both build scripts. See
  RELEASE_CHECKS.md for the paired version and installer contract.

# Windows Lite 0.1.20 / Android Lite dev59: routes, spectating and navigation

This pair includes the intervening armory and presentation work below. Existing
profiles, equipment and map preferences are retained. No change to the authored
Facility Bunker or Colditz Castle levels. No new public server or online mode.

## Navigation and controller presentation

- Fixed Windows Zombies selecting Colditz when the player chose Bunker. The
  extra Horde launch action shifted the old numeric offset by one. Build and
  execute each map row with the same identity, including repeat selection.
- Distinguish a highlighted map preview from the active selection. Present
  layouts for the original maps and illustrated previews for the seven arenas.
  Retain separate arena and survival choices. Back from Bot Setup restores the
  calling row. Adjust bot counts in either direction from the keyboard or pad.
- Added high-contrast focus, contextual summaries and cleaned, aspect-fitted
  Xbox face/trigger prompts shared by both builds. Android keeps text hints
  for narrow displays and when an icon is unavailable. No changes to bindings.
- Team Deathmatch ends at 100 combined team eliminations or ten minutes.
  FFA remains 30, Hardpoint 120 points, Search first to four rounds.

## Play

- Revised Dry Dock, Lantern Row, Alpine Switch, Ochre Court, Midway, Painted
  Steps and Brass Arcade. Added cover, crossing routes and explicit objective
  positions, separating early team sight lines and the opening plant. Shared
  site data feeds both implementations. Check all opposing deployment slots,
  not just the two formation leaders. Extend roof-edge rendering without
  making a second, non-colliding floor.
- Search teams split responsibilities, keep an operator available as bots die
  and prioritize a planted objective. Reduce distractions while on duty. Bots
  have to travel to the site. No artificial minimum round duration.
- Survival allies retreat and reposition around threats. A downed crew member
  cannot simply respawn on a short free timer. Wave recovery is for downed
  members, not a free refill for the healthy crew. No extra health or damage.
- Follow a live teammate in first person after elimination in survival and
  Search, including AI allies when no human is available. Keep each viewer's
  state independent and return control on recovery or the next round.
- Smooth the sprint transition and use different exhaustion/resume thresholds
  to avoid oscillating between run and walk on each frame.

## Reproducible checks

- Run python -B Client/content/deathmatch/author_arenas.py --check. The Lite
  test executable accepts --lite-menu-check, --lite-arena-selftest,
  --lite-horde-start-selftest, --lite-crew-trial and the team/search self-tests.
  Use disposable test profiles. Menu captures include simulated XInput, not a
  physical controller. Timed bot rounds are controlled trials, not guarantees.
- Android/tests/MatchStartupCheck.java exercises menu actions in the Activity,
  including selection of the opposite survival map, repeat confirm, independent
  saved arena, two-way bot adjustment, returning focus and live match snapshots.
  Virtual inputs and renderer tests do not certify physical device performance.

# Windows Lite 0.1.19 / Android Lite dev58: keep reloads in view

- Includes the 0.1.18/dev57 Horde crew, individual art and class changes below.
  Visual checks on the candidate showed the legacy Android drop motion was
  hiding the animated hand, especially halfway through the reload. The Windows
  art was low too. The 17 atlas-based views now lift proportionally to sprite
  height on both platforms. No extra textures or gameplay timing changes.
- The Windows Horde test checks visible body area at three stages for all 17
  entries and both widths. Companion GLES checks compare actual hand pixels
  against the same pose without the hand layer. These are controlled views.
- Competitive AI and the seven-map pass remain queued for the next update.

# Windows Lite 0.1.18 / Android Lite dev57: independent Horde crews

- Replaced the idle player-follow order with autonomous patrols. Windows uses
  staggered walkable-cell searches; Android scores open patrol lanes and reuses
  route fields for more distant resupply. Both spread out from other crew,
  withdraw under pressure, reload between fights and assign one nearby rescuer.
- Each crew member spends their own run points. They seek health and ammunition,
  buy a supported weapon when needed and use matching wall stations for up to
  ten upgrades at player prices. Each level adds 8.5% of base bot damage. Keep
  an ammo purchase in reserve. Wave rewards go to surviving crew too. Scores,
  player equipment and profile wallets are not consumed by bot shopping.
- Android allies now spend ammunition on misses too. Weapon cadence replaces
  the fixed survival attack delay. Supply purchases stay out of deathmatch.
- New AI-generated art for 17 additions in the competitive and mystery-box pools:
  four authored first-person poses per entry. Reload motion composites a shared
  16-frame glove sequence; flash animation uses eight phases. These are not 24
  unique paintings per weapon. Character pose families remain shared.
- Added individual handling, falloff, reload timing and aim spread. Long-range
  views magnify the world without magnifying the HUD. The three fixed scopes
  retain a clear center. Android Zombies setup can toggle unlocked optics on the
  default starter or active class for each player. Existing saves keep their IDs.
- Tests: Windows --lite-horde-start-selftest and Rust arena tests with fresh
  exported maps cover walking to a wall, prices, caps, reserve, player isolation
  and patrol independence. The Windows test also draws both viewport widths.
  Candidate status only; release, device and controller checks are separate.

# Windows Lite 0.1.17 / Android Lite dev56: multiplayer armory

- Internal dev54 was withheld. Dev55 fixes a blank row at the join between
  survival rules and the box pool that caused the native parser to reject it.
- Dev56 reduces the size and glow of dropped cases after the Dry Dock render
  check and places bot and player drops apart, checking wall clearance.

- Added 13 primaries and four sidearms to Create a Class for competitive
  play, with their own stats, unlocks, mastery and bot loadout choices.
  Eliminations can drop them for the current life. The existing AK-47 and
  original 12 slot numbers, saved classes, levels and XP are unchanged.
- Primary unlocks: MP5 (4), M4A1 (7), Remington 870 (10), UMP-45 (18),
  Dragunov SVD (23), M1014 (28), MP7 (32), SCAR-H (39), L96A1 (52),
  FAMAS F1 (60), Vector (68), AA-12 (84), Barrett M82 (96).
- Sidearm unlocks: M9 (2), USP .45 (15), Glock 18 (48), Desert Eagle (75).
- Existing animated family poses and audio are shared; these are not 17
  unique art sets. The three new marksman choices cannot equip a red dot.
- Both Zombies mystery boxes can roll the map's original six weapons plus
  all 17 new ones. A repeat fills the magazine and never lowers reserve ammo.
  Windows keeps its bonus pickup. No new wall buys or Zombies spawn classes.
- Dropped weapons now use a compact 3D case, not a first-person sprite with
  floating hands. Android batches the cases. The pickup prompt names the item.
- Replacing a class weapon clears its old optic before validating the save.
  Neither a save reset nor a new profile is needed.

# Windows Lite 0.1.16 / Android Lite dev53: Horde starts and Colditz courtyards

- Both editions have an explicit Start Horde with Bots action. It starts the selected
  survival map with at least one ally; Deathmatch retains its own arena and bot roster.
- Forward sprint takes priority over aiming down sights and cancels the active reload
  for that seat. Pressing fire also interrupts a reload when a round is available;
  holding fire against an empty magazine does not repeatedly restart the animation.
  Cancelling before the magazine is seated leaves clip and reserve untouched.
  Cancelling after that point keeps the rounds already transferred.
- Android's Split Screen tab now opens a fresh survival setup when entered from a
  different section. Horde does not apply team deployment rules. Windows sets the
  new game mode before loading its content.
- Wave entrances prefer unseen locations, but watching the last reachable entrance
  from a safe distance no longer bans it. Locked doors and occupied entrances still
  block spawning. Early Colditz waves retain the map's intended guards.
- Colditz skyline geometry follows permanent courtyard masonry, breaks at doors,
  and uses a continuous upper roof course. Interiors have timber ceilings instead
  of rotated wall panels. The Windows courtyard haze fades across the threshold.
- Regression checks cover live hostile spawns, both survival maps and the castle
  shell footprint. No changes to saved profiles or existing matches are required.

# Windows Lite 0.1.15 / Android Lite dev52: Helicopters and squad radar

- Competitive multiplayer support now deploys a modeled, hovering helicopter
  with animated rotors, a distinct rotor sound, weapon reports and a map symbol.
  Cyan indicates friendly support; salmon indicates hostile support.
- A hostile helicopter has 120 hull health. Shooting through a wall or hitting
  a friendly helicopter does not damage it. Destroying it removes its marker
  and cancels its remaining attacks; it is not a player elimination.
- Bots can earn their own helicopter with nine kills in one life, so a solo
  player in a bot match can encounter and shoot down hostile support too.
- Living friendly bots stay visible on team radar without having to fire or
  wait for a UAV. Free-for-all has no friendly team. Zombies retain co-op
  markers but do not get helicopters. No save migration.

# Windows Lite 0.1.14 / Android Lite dev51: Tracers and iron sights

- In first-person Zombies, the tracer starts at the displayed weapon, using
  separate idle and firing artwork and the rendered pose (including recoil,
  bob, cropping and ADS). Each viewport uses its own shot and weapon.
  Tracers do not transfer when switching weapons or viewing another player.
- Calibrated the Bunker SMG, Sten, MP40 and Thompson iron sights to the
  actual post or aperture, rather than the first opaque pixel on the hood.
  Windows and Android share the calibration; optic lenses retain their own zero.
- These are presentation changes. Damage, shot resolution, intentional spread,
  progression and save formats are unchanged.

# Android Lite 0.1.13-dev50: Match startup crash

- Fixed the first gameplay HUD update crashing the GL thread. The APK had
  added five combat fields but was still copying 35 integers from a 30-integer
  polling buffer. Team Deathmatch reproduced this; the same code serves Zombies,
  other competitive rules, and both split-screen seats.
- Read native player status once per seat, directly into that frame's HUD snapshot
  when publishing, or a same-sized reusable buffer on sound-only frames. This
  preserves one-shot sound flags, reticle and XP data without a redundant copy.
  No Windows, save-format, class, map, or gameplay-balance change.
- Regression: `Android/tests/MatchStartupCheck.java` enters via the installed
  Activity and requires multiple HUD snapshots and an advancing simulation clock
  for each active seat. Renderer-only instrumentation does not cover this path.

# Windows Lite 0.1.13 / Android Lite dev49: Combat feedback and support

- Living zombies and opposing deathmatch bots and players have overhead health
  bars, including at full health. Each viewport uses its own allegiance and
  camera. No bar belongs to a corpse, friendly teammate or historical replay.
- Weapon and melee hits award contact XP; HUD feedback uses the player's actual
  gain rather than a fixed score illustration. Reloads use sixteen intermediate
  motion keys over the original artwork without changing ammo commit timing.
  The Beacon monitor follows its weapon. Hip-fire reticles respond to movement,
  stance and firing; the Beacon gets a circular sight. Zombies upgrades show the
  numeric level and tint short-lived bullet traces from pale gold to deep red.
- Deathmatch support now requires 5, 7 and 9 personal kills for UAV, airstrike
  and helicopter. UAV sweeps every three seconds for twelve seconds, reporting
  last sightings rather than tracking between sweeps. Calling an airstrike
  opens your own map; choose a floor location and confirm, or cancel without
  spending it. Impacts cross the chosen area after a warning.
- Molotovs shatter at wall or ground contact with a visible initial fire burst.
  The lingering fire is separate from the one-time impact. Android no longer
  draws the intact bottle after ignition.

- Zombies now rotate among reachable entrances after doors open instead of
  returning to the first usable row in Android's authored list. Both editions
  favor unseen approaches, avoid recently used rooms, consider both living
  seats and favor a shorter walking route. If no safe entrance is available
  the wave retries without using up a spawn. No doors or wave caps change.

# Windows Lite 0.1.12 / Android Lite dev48: Side passages and mounted sights

- Players, Deathmatch opponents and friendly survival bots recoil when hit and
  tip from their feet onto the floor when killed. Each viewport independently
  draws the victim's character and weapon. Bodies are visual only: they do not
  block movement or shots, award extra kills, or delay drops or respawns.
  The fall takes 0.48 seconds. Up to 32 recent bodies can remain for eight
  seconds with corpses enabled; Android reduced motion skips straight to rest.

- Added a three-cell-wide bent flank route on each of the seven Deathmatch-only
  maps: Pump Gallery, Kitchen Passage, Snow Fence Traverse, Kiln Passage,
  Booth Service Walk, Mural Switchback and Coppersmith Hall. Route markings,
  corners and cover use existing local materials. Bunker and Colditz layouts,
  map IDs, save data, gun balance and mastery thresholds are unchanged.
- Equipped optics show a lit point **on the gun** during hip-fire and use
  weapon-specific integral sight artwork in ADS. Android now uses the desktop
  mount positions through recoil and reload, including the Thompson's four
  reload frames. Its ADS dot is rendered with the actual aperture in the same
  GLES viewport, not by an asynchronously refreshed HUD. The Beacon-70,
  Lee-Enfield and Kar98k retain fixed sights.
- Settings > Gameplay HUD switches the combat stat strip between Android's
  compact two-line layout and Windows' labeled tiles, for solo or split play.
  Platform-native defaults are preserved. Touch controls, gamepad input,
  objectives, prompts, radar and each seat's stats are independent of style.

# Windows Lite 0.1.11 / Android Lite 0.1.11-dev47: Competitive Support

- Added Hardpoint to the offline Deathmatch rules. Occupied hills award a
  point per second; contesting a hill stops scoring. Hills switch every 45
  seconds, with a 120-point target and the existing ten-minute match limit.
  Bots seek and spread out in the hill when not fighting. The objective and
  team scores are visible during play.
- Added human killstreak support in Deathmatch rules only: three kills earn
  UAV, five earn Airstrike and seven earn Helicopter. Press K, D-pad Left +
  RB, or Android's Call button. UAV marks opponents on that player's map;
  strikes are delayed, aim-local and blocked by cover. Helicopter is an
  off-screen support effect with four pulses, not a rendered aircraft.
  Support cannot harm its owner, hit allies, earn gun XP or chain into more
  streaks. Death resets unspent rewards, not support already on its way.
- Expanded the timestamped match journal with executed weapon and movement
  actions and preserved separate split-screen attribution. Existing saves
  and recorded history remain readable.

# Windows Lite 0.1.10 / Android Lite 0.1.10-dev46: Team Readability

- Team Deathmatch and Search and Destroy distinguish visible allies with
  cyan triangles and opponents with coral diamonds. Each seat displays
  its own team. Team rosters identify Red and Blue, without changing classes.
- Each side starts in a distinct deployment area with up to six clear
  places and no overlapping bodies. The same rule applies at Search and
  Destroy round starts, and the sides swap with attack and defense.
- Regular Team Deathmatch respawns still use the existing spread-out
  spawn system. Free for All, Zombies and profile data are unchanged.

# Windows Lite 0.1.9 / Android Lite 0.1.9-dev45: Search and Destroy

- Added offline Search and Destroy for solo with bots and split-screen on
  the existing Deathmatch maps. Zombies are unchanged.
- Teams switch sides between rounds. Win by eliminating the opposition or
  completing the site's objective; first to four rounds wins. Round wins
  are recorded on the match board separately from career kills.
- Each seat sees its own role, timer, and interaction status. Bot teammates
  and opponents use the objectives. Eliminated players return with their
  starting class in the next round instead of respawning immediately.

# Windows Lite 0.1.8 / Android Lite 0.1.8-dev44: Cover, Teams and Careers

- Reworked all seven added arena layouts with more cover and lower-exposure
  spawns; left Bunker and Colditz layouts unchanged.
- Added offline Team Deathmatch. Free for All and Team Deathmatch use a
  30-elimination default with a ten-minute cap.
- Bot profiles retain earned XP and weapon/perk mastery. Bot loadouts use
  their own unlocks. Added five career levels above the existing 100.
- Restricted Red Dot to compatible weapons without invalidating old saves.
- Android: use the regular menu controls to choose maps, require a fresh
  controller press to confirm in modal menus, and fix pause button handoff.
- Clean Thompson first-person and reload exports; use transparent actor art
  and opaque grounded fittings where intended.
- Record the Riposte review and complete MIT notice in source and packages.

# Windows Lite 0.1.7 / Android Lite 0.1.7-dev43: Deathmatch arenas and Beacon-70

- Seven original offline Deathmatch arenas: Dry Dock, Lantern Row, Alpine Switch, Ochre Court, Midway, Painted Steps, and Brass Arcade. Each has its own surface palette, indoor/outdoor routes, cover and 12 grounded starting positions. Original Facility Bunker and Colditz remain selectable. The new arenas are not offered in either Zombies mode.
- Windows and Android share the authored arena collision grids and start positions. Sculta landmark dioramas distinguish the arena choices; they are menu artwork, not full gameplay screenshots. Painted Steps uses flat collision with scenic height, not climbable stairs.
- Added in-match material landmarks: salt-streaked gantries and freight doors, lacquer storefronts and lantern walls, a red railcar and track beds, blue tilework, striped booth panels and boardwalk markings, coral facades, and brass-and-blue vault details. Materials are assigned to specific world tiles and reuse each arena's single texture atlas.
- Use world-tile ceilings rather than turning the whole ceiling layer off outdoors. Keep sky and the Colditz exterior visible through openings; bound the extra castle rendering to nearby openings and blend Bunker wall tint and Android distance fog at the boundary.
- Beacon-70 is a full-auto primary that unlocks at career level 45 in Deathmatch. In Bunker Zombies, buy it in Cryo Storage for 3,400 match points; refill for 1,250. Its 70-round magazine trades damage and reload speed for capacity. The six first-person poses and live on-gun counter are independent per player; third-person uses the shared rifle animation set. The rifle has integrated sights rather than an optional red dot.
- Existing Deathmatch weapon order and legacy unlock levels are unchanged. No network mode is enabled.
- On each new arena, orient spawns toward open routes instead of leaving either seat looking straight at a nearby wall. Preserve the original first-person weapon atlas pixels and animation rows when appending Beacon-70.

# Android Lite 0.1.6-dev39: accurate match action history

- Save buffered shots and other actions before a normal match end, return to the main menu, or exit. Backgrounding the game also flushes pending actions.
- Record actual UTC alongside active match time. Time spent paused no longer shifts the next event's timestamp backward.
- Record successful dropped weapon and ammo pickups, repairs, station uses, optics, and damage upgrades separately from button presses. Previous records keep their original values.

# Windows Lite 0.1.6 / Android Lite 0.1.6-dev38: save transfers

- Profiles now offers an all-profile save export, starting in Downloads, and an import picker for a file from the same platform. Restore individual careers without merging the shared wallet, or explicitly restore the entire save and its farm.
- Save files include available match history, settings, achievements, and optional profile PIN verifiers. Historical records keep only events originally recorded. New Android human-player matches batch timestamped control, shot, hit, kill, pickup, reload, door and wall-buy events; Windows saves timestamped primary gameplay shots and tracked objectives and pickups.
- Android kill feedback shows a red X even on red-enemy and headshot eliminations; headshot kills retain gold ticks. An earlier nonlethal headshot no longer hides a normal kill marker.

# Android Lite 0.1.5-dev37: pause and floor visibility

- Controller Start stays paused after the opening press. Release a new press to resume; repeated key-down events do not resume the match.
- Distinguish dropped supplies and weapons from the floor with small, depth-tested markers and larger pickup art. Move the Colditz Prisoner Quarters amulet shard out of a solid wall.
- Keep wall-buy textures in a dedicated slot range and test the Bunker AK-47 from the normal menu-to-match path with all artwork loaded.

# Android Lite 0.1.5-dev36: readable wall buys

- Keep all 11 Bunker and Colditz wall-buy illustrations in their original proportions, centered on the authored wall surfaces in solo and split screen.
- The wall-buy prompt, purchase, refill, upgrade, and optic purchase now use the same visible panel for each player. Looking at the Bunker AK-47 no longer selects the nearby shotgun just because it is closer. Wall buys stay disabled in Deathmatch.
- Move the Colditz Thompson purchase point onto the open side of its own sign, where its prompt and purchase are accessible.
- Preserve the current buy and refill prices. The disabled art-only prices remain removed. This is an Android-only candidate; Windows and original installations are unchanged.

# Android Lite 0.1.5-dev34: map artwork assignments

- Bunker and Colditz use the Windows ammo and Mystery Box artwork on separate, correctly oriented 3D faces. The Android Colditz ammo station moves out of the solid rock it inherited from Bunker's coordinates, onto open floor in the Inner Courtyard. Supply stations remain unavailable in Deathmatch.
- Wall-buy textures are exported and bound by weapon ID using the Windows dedicated art selections. Quick Reload uses the authored wall anchor and each player's purchased frame; power switches and traps show the correct on/off or active marker.
- Clean the Colditz shard with the same Windows alpha preparation and draw it as a grounded crystal. Deathmatch drops use the actual weapon art on the ground, not a miniature wall-buy panel. Throwables use their named pickup art.
- This is an Android-only update. Existing Windows installations are unchanged.

# Windows Lite 0.1.5: Colditz frame pacing

- The Rust window's engine now composes gameplay with the existing OpenGL world renderer before transferring the frame. Colditz no longer rebuilds the textured castle through software every time the camera moves. Geometry, texture quality, and both independent split-screen cameras are retained.
- The first gameplay frame no longer decodes the three large fallback enemy sheets unless a visible enemy actually needs them. Work on unsupported graphics drivers still falls back to the previous renderer.
- Original Local and Native editions are unchanged. The Windows setup includes the already verified Android dev33 companion and matching Android source; no new Android build was produced for this Windows-only change.

# Android Lite 0.1.4-dev33: Colditz healing visibility

- The four first-person amulet frames now use the Windows chroma-key and frame-edge cleanup during Android export. The gloves, amulet, glow and animation timing are retained; the world can show through the formerly opaque green backing. No per-frame filtering, new textures, or change to healing rules.
- Windows Lite follow-up (queued, not fixed in this release): profile the severe slowdown immediately after Colditz loads. Measure frame times and individual passes from the spawn camera, courtyard and interiors in solo and split screen before changing quality; compare against Bunker and recheck clarity after any fix.

# Android Lite 0.1.4-dev32: combat playback and crowd movement

- A killed survival enemy now falls using its actual facing before becoming a floor corpse. The visual pose cannot attack, block players or award a second kill. Trap damage uses the same death transition. Reduced-motion presentation can skip the fall.
- Deathmatch replays keep the killer's equipped optic and action timers, interpolate the camera between recorded poses, and never interpolate across a new life. Player shots use the offline Windows angular allowance for bots and split-screen opponents; walls still stop shots.
- Enemies separate around corners, use pack cohesion and retry the walkable direction if blocked. A stalled crowd can alternate its sidestep without teleporting or opening doors. Neither Windows gameplay nor an original installed edition is changed.

# Android Lite 0.1.4-dev31: sight transitions and impact movement

- Iron sights now use the Windows hip and ADS opacity curves rather than a single-frame swap. A fully aimed sight is locked to the shot center. Equipped red dots retain the Windows clean switch at halfway. Hip roll, per-gun walking sway, shotgun pump, reload twist and scale use the reference pose math; reduced-motion users can still suppress visual motion.
- Nonlethal player gun hits in survival nudge the enemy away from the shot and animate a directional flinch. The impulse respects walls, closed doors, props and other actors. Shoulder-camera convergence and the shot itself now share the crawler's actual directional body bounds.
- Firing, movement and ADS rules apply per player on either map. This changes only the Lite Android runtime, not Windows or the original editions.

# Android Lite 0.1.4-dev30: Windows combat and encounter timing

- Each gun imports its Windows trigger type, shot pattern, ADS spread, damage falloff, zone multipliers and reload commit point. Movement, stance, jumping and perks affect spread. Firing samples the aim before applying view kick; pitch and yaw recover per weapon and per seat.
- Reloads stage ammo once, observe the speed pickup and Quick Hands cap, and display the authored poses including all four Thompson frames. Hip presentation follows movement, sprint and firing; the comfort option remains available. Bunker frag release now occurs during the throw.
- Waves use Windows offline population budgets, active caps, spawn timing, five-second intermissions, clear rewards and reserve refills. Both human seats participate. Deathmatch ends at 12 eliminations or ten minutes and ranks humans alongside bots for placement awards.
- Survival enemies retain their map-specific rosters. Category-based tactics, collision radius, melee contact range/cooldown, armor absorption, stagger speed, pack steering, outdoor night boosts and the Red-Eye Stalker rush cue now replace several generic Android rules. Decoys can interrupt an attack. See Android/GUNPLAY_AND_HORDE_AUDIT.md for boundaries.

# Android Lite 0.1.4-dev29: touch, split-screen aim and Colditz guards

- Hold the movement stick forward for 340 ms to request sprint. A ring fills while the gesture arms. Pull back or release to stop; aiming or firing interrupts it. The existing stamina and movement rules still apply. In Settings, switch to the separate Run button if preferred. Dragging the Fire button can now steer the view without lifting the firing thumb; this option can be disabled independently.
- ADS mode, look sensitivity, mouse acceleration and these touch preferences belong to the operator. Existing ADS/look settings seed profiles that have not customized them. Both seats can adjust their own aim settings from Controls. Captured and relative mice use the same bounded Windows response; menu row navigation stops at the ends, while section switching still wraps.
- Colditz survival uses each armed guard's Windows weapon role for range, engagement spacing, firing delay, accuracy and damage. Accuracy uses the targeted player's stance and velocity. Bunker enemies, infected, baton users, survival allies and Deathmatch bots do not inherit guard weapon behavior.
- Windows Lite is unchanged. Android still needs end-to-end physical controller, lifecycle, visual and sustained performance acceptance. See Android/WINDOWS_PARITY_LEDGER.md.

# Android Lite 0.1.4-dev28: combat feedback and enemy roster

- Confirmed body hits, kills, headshots and headshot kills now have separate timed markers in the shooter's viewport, including ADS. Repeated impacts on a dead actor do not play a confirmation or award another kill.
- Package the Windows sound bank, including generated fallback files. The Android mixer selects authored variants and layers, streams room ambience and loads short clips off the render thread with a bounded cache. Opponent gunfire has distance attenuation and split-screen uses one shared report.
- Use Windows common and rare spawn weights, wave gates, and late health/damage scaling for the Bunker and Colditz rosters. Preserve the gradual Colditz infected transition from waves 5 through 20.

# Windows Lite 0.1.4: clean exit

- Exit Game no longer runs cache cleanup or another frame after controller input closes the game form. A deliberate in-game exit sends an explicit end-of-session response to the Rust window. Unexpected or truncated frames and unsuccessful engine exits are still errors.
- Regression coverage uses disposable profiles for controller-menu exit, keyboard-menu exit with pending input, and a host-initiated close. No profile, asset, or saved-match format changed.

# Android 0.1.4-dev27 (private offline candidate)

- Records now shows each ranked player's handle, bot designation, level, total score, best score, kills and runs beside the selectable list. Changing period or hiding bots updates both sides from the same query.
- Farm shows the outstanding block count and the current operator's estimated share of the pending miner pool. These figures read existing data and never create a reward or round up the wallet.
- Added Windows-style keyboard row selection, first/last row, page movement, action activation and independent details scrolling. Split gameplay still accepts only its assigned controllers; modal text entry keeps its own keyboard.
- A/Space now vaults eligible authored furniture with a short eased motion, falling back to an ordinary jump elsewhere. Occupied landings, doors and walls remain solid. A D-pad hold leans the first-person camera without moving the body. Existing customized keys survive the two new bindable actions.

# Android 0.1.4-dev26 (private offline candidate)

- Each operator has a solo keyboard layout. Change or restore a key using a controller, keyboard or touch. Assigning an occupied key swaps the two actions. System Back remains available, and keyboard input cannot drive either seat in split screen.
- Forward sprint, slide eligibility, stamina, crouch/prone speed, jump and ADS movement now use Windows reference values. Left-stick click can initiate a slide; direct weapon slots only select weapons that seat actually owns.
- Controller footer art uses the Windows icon crop. This is not a change to the Windows executable.

# Android 0.1.4-dev25 (private offline candidate)

- The six menu sections use the Windows palette and controller prompt art. Section, detail, Controls and Status shortcuts preserve focus. An open profile form keeps typed text if controllers disconnect and offers its pad keyboard again when they return.
- Colditz courtyard faces use the authored Windows texture coordinates and lighting instead of sharing a generic dark rectangle.

# Android 0.1.4-dev23 (private offline candidate)

Dev22 failed its compile gate before delivery. Dev23 separates the visual shot-contact method from gameplay damage.

- Scroll long controller dialogs with the right stick without moving the selected button. Both right-stick axis conventions are recognized by menus and gameplay. Disconnect, dismissal and focus loss cancel held scrolling.
- Deathmatch bots retain named personalities across lives. Visible hit reactions, not hidden health, inform target choice. Hearing range and interest, engagement distance and reaction timing differ by personality. Zombies and survival allies keep their existing rules.
- Bullets striking actors, stone, metal, glass and breakable objects draw short, depth-tested animations from the Windows impact sheet. The world-space effect is shared by both players; it cannot deal damage or affect score.

# Android 0.1.4-dev21 (private offline candidate)

- Operations and Settings explain the highlighted action as on PC; compact screens retain the operator, both seats and map summaries. The section prompt now includes the PC trigger shortcut. A held right stick scrolls the details even when the OS only sends a single axis event; neutral, disconnect or losing focus stops it.
- Both split viewports show both seats' live kills, earned score and unspent points. The full standings include deaths and use the Windows sorting rules instead of fixed seat order. The full standings and map remain independent and have priority.
- Farm adds minted supply, pending miner fees and marketplace/ledger totals. All are reads of the offline ledger, never credits.
- Fallen hostiles now rotate, travel and settle with four Windows-style impact animations. Visual selection does not consume gameplay RNG, enter a closed passage, or override reduced motion.

# Android 0.1.4-dev20 (private offline candidate)

- Records shows the player count, runs, score and kills for the current human/bot
  and date filters, across every page. Farm shows owned miners and cards, active
  versus network power and next block reward from the existing offline ledger.
- Both split viewports reuse GPU vertex layouts, reject only fully offscreen
  billboards, and share the simulation's cached navigation fields. Path fields
  still change when players move between cells, die or revive, or doors open.
- Fallen hostile survival enemies use the map's authored floor sprites. A profile
  setting controls their display. Deathmatch players still disappear on death.
- Grenade and prop explosions use the Windows eight-frame fire sheet and firing
  briefly lights nearby surfaces for the firing camera. Comfort settings reduce
  motion and disable the local muzzle flash lighting.

# Android 0.1.4-dev19 (private menu presentation update)

- The Operations panel shows the active operator, map, level and career kills;
  wide split-screen setup shows each seat's chosen profile and level.
- Profiles lists the three actual operators separately on the controller rail.
  Touching an operator preview makes the same selection. Profile stats show
  XP, level, kills, best score, best wave and total runs. A maximum of three
  isolated operator frames is cached, not three full sheets.
- The offline menu test can compare all six sections against the real Windows
  shell using OS-level virtual controllers, including character selection and
  return from Controls. Compact layouts keep the interactive rows.
- The Android-only content exporter reads the equipped weapon's exact
  Windows reload timing for its third-person pose, including replay. Older
  exported fixtures can still use the Windows defaults.

# Android 0.1.4-dev18 (private controller update)

- Reconnecting both pads in reverse order no longer swaps P1 and P2 when
  Android can identify them. A surviving seat is protected. If neither pad
  can be identified, P1 presses Start rather than accepting a random order.
- Holding an analog stick or hat now scrolls menus and dialogs at a paced
  rate without waiting for the driver to generate extra motion reports.
  Centering the stick, losing focus or closing the dialog stops the repeat.
- The Bunker ammo crate's rotated footprint now participates in survival
  partner placement, player movement and shoulder-camera clearance. This
  removes the near-camera brown panel at P2 spawn without moving the crate.

# Android 0.1.4-dev17 (private development candidate)

- Split peers use the Windows forward-depth height and pixel aspect. A living
  partner near the shoulder boom shortens the camera's travel. No player is
  removed from the world. Each viewport retains its own depth testing.
- Directional reload, melee and throw poses move through action phases; replay
  samples retain the original phases. A batched, depth-tested floor shadow
  grounds human and bot player silhouettes without changing collision.
- Deathmatch bots keep individual courage and preferred sides across lives.
  Tier affects occasional hesitations. Confident bots try a short reachable
  flank from a visible opponent without changing the point they are aiming at.

# Android 0.1.4-dev16 (offline development candidate)

- Fixed split-screen survival spawns relative to the players' initial gaze,
  including in the Colditz courtyard. The second player now stands alongside
  the first as in Windows, instead of obstructing their initial camera.
- Controller left/right adjusts the highlighted setting directly, including
  resolution, frame limit, audio, text size, accessibility and bot skill.
  Both controller shortcuts and touch activation remain available.

# Android 0.1.4-dev15 (offline development candidate)

- Y opens Controls and Back restores the selected menu row. X opens or
  dismisses Status. Menu bindings do not override a player's combat layout.
- Split-screen gives the initiating controller Player 1 instead of assigning
  seats by Android discovery order. Player 2's scoreboard, item and camera
  controls follow their own seat. Both profiles keep their own bindings.
- Career and farm records page through older entries. Owned card serials have
  individual actions. After-action screens can cycle humans and bots, open
  standings, and return to the same participant.
- Third-person view follows the Windows left shoulder with obstruction checks;
  Bunker and Colditz use day/night lighting, and Colditz has guard cues. The
  mobile settings include frame limits, split quality, audio and motion options.
- Deathmatch bots now track instead of snapping instantly, choose bursts by
  weapon, and can recover a useful dropped primary between fights.
- Android only. No Windows update, save migration or public release.

# Android 0.1.4-dev9 (offline development candidate)

- Controller use/reload no longer depends on wave announcements. Paused stick
  sensitivity and inversion apply immediately to the selected player.
- PC-style crouch, prone, shoulder throws and selected equipment; separate
  throwable inventories and counts per seat, plus touch cycling. Existing
  custom binding permutations migrate without losing their assignments.
- Triggers switch menu sections, like shoulder buttons. In split play only
  assigned controllers can pause; an unrelated input device cannot interrupt.
- Restored authored daytime floor tiles, courtyard sun and room-specific
  bunker lighting using the static mesh. Matches vary the bot seed and include
  the Windows Christmas-week rookie mix in mixed-difficulty deathmatch.
- Android only, same offline identity and saves. No Windows release changes.

# Android 0.1.4-dev8 (offline development candidate)

- Edit five classes per profile, map and mode. Back discards changes; Save &
  Equip applies the selected slot. Pick a primary or sidearm directly in
  deathmatch setup. Existing saved classes are read without migration.
- Inspect, list, withdraw or send individual miners from My Miners. A focused
  numeric pad allows controller-only GOLD prices and transfers.
- Split-screen players and kill cams use the Windows directional action poses,
  including prone pistol colors. Jumping lifts the visible body off the floor.
  Only participating human character variants load their extra pose textures.
- Windows installations, profiles and game rules were not updated.
- Added PC-style all-time/weekly standings and ten-player pages, volume in
  ten-percent steps and selectable linear/nearest filtering. Dialog keypads
  use explicit directional neighbors and retain batched gamepad samples.

# Android 0.1.4-dev7 (offline development candidate)

- Replaced the cycling mode picker with the Windows Lite Play menu,
  six sections and dedicated match setup, bot setup and achievement pages.
  Access match controls without abandoning a paused game. Results support
  previous/next player, leaderboard, replay and return to menu.
- D-pad, left stick, A/B and bumpers navigate the menus. Dialogs have
  their own controller input handling; a pad can enter names, PINs and
  market amounts without relying on a system touch keyboard.
- Deathmatch bots retain a visible duel but immediately lose line of sight
  through a closed door. They investigate a fixed, uncertain firing location
  or a last-seen location, then patrol instead of tracking players through walls.
  Wounded/reloading bots seek reachable cover, recover and peek. Crew without
  a hostile contact can regroup with a living teammate.
- No Windows binaries, profiles, career schema, maps or signing identity changed.
- Landscape menus use the Windows left action rail and a separately
  scrollable details pane, with a persistent profile/level header and
  section bar. Narrow layouts retain a single scroll surface. Added
  leaderboard search and access to Player 2 profile and PIN from split setup.

# Android 0.1.4-dev6 (offline development candidate)

- Eight gameplay buttons can be reassigned per profile. Assigning an
  occupied button swaps actions, so no action is lost. Menu A/B, pause,
  triggers and map/scoreboard remain reserved. The Colditz heal chord
  follows the selected weapon-switch and stance buttons for that seat.
- Restored Windows' 24% stick dead zone, blended response curve, default
  turn speed and gradual 32% ADS slowdown. Corrected vertical aim direction
  for the controller, relative mouse, keyboard arrows and touch drag.
  Each profile can invert its controller pitch and tune its speed.
- Windows' 100/90/75/67/50% render scales now size the 3D surface only.
  The native Android menus, HUD and touch hitboxes stay at device resolution.
- Deathmatch bots and survivor teammates prefer visible opponents, hesitate
  after acquisition according to their skill, and keep a short last-seen
  memory. In sight, they approach, back off and strafe instead of halting at
  a fixed radius. Mixed rosters sample the six normal Windows skill tiers.
  Hostile zombies retain their previous pursuit and attack behavior.

# Android 0.1.4-dev5 (offline development candidate)

- Use the Windows maps' prop HP, ballistic hit radii, shoot-through flags,
  cracked glass, break replacements and explosive barrel definitions. A
  destroyed object no longer blocks human movement. The GPU refreshes
  furniture separately from the static map mesh.
- Window hits respect the wall face, horizontal opening and shot height.
  Breaking the glass does not delete the wall or make a new doorway.
- Restore floor breaches and their three authored repair stages. Each
  successful repair restores up to 18 HP and gives the acting seat 10
  spendable points; full repairs cannot be farmed for score or XP.
- Restore the survival ammo case: it stocks owned weapons and tops up the
  equipped magazine, for the map price. Repairs and ammo cases are disabled
  in deathmatch. No Windows, original-game or profile schema changes.

# Android 0.1.4-dev4 (offline development candidate)

- Added PIN-optional profiles, human/bot rankings and run histories, per-seat
  score and XP, achievement notifications and a participant-by-participant
  results recap. Exiting through the pause menu keeps earned progress but
  does not declare a competitive winner.
- Ported the offline farm and both card markets: animated rigs, block clock,
  catch-up, proportional mining, serialised skins, equipment and transfers.
  Miner/card ownership, funds, escrow and fees change in transactions.
- Added five editable classes plus default kit, class perks, persistent
  mastery, both-map Deathmatch loadouts and individual red-dot/skin art.
- Ported directional actors, grounded props, perk stations, wall panels,
  power/trap/box interactions, melee, amulet, throwables, loot and the gradual
  Colditz infected transition. Added map-specific weapon reports.
- Restored jump and stance, damage upgrades on hold-Use, minimap, expanded
  per-seat map and scoreboard, distinct competitive HUD, bot navigation
  and revives, ammo-preserving drops, health regeneration and kill cams.
- Added isolated Android career/economy instrumentation and regression
  traces covering both real maps. No Windows reinstall, original save
  migration, new server or network requirement.

# Android 0.1.4-dev3 (development)

- Added an offline Rust/OpenGL ES match runtime that reads the authored
  Bunker and Colditz map data, with original texture and weapon art.
- Added touch and gamepad input, split-screen viewports, survival and
  bot deathmatch flows, per-player points and ammo, and starter audio.
- Show a loading screen until the first world frame is ready. Normalize
  native diagnostic paths so release binaries do not expose a build path.
- Kept this separate from the Windows candidate and original installs.
  Still not feature-complete with Windows. See [Android build notes](Android/README.md).

# Android parity work (unreleased)

- Added portable wall, door, floor and ceiling queries and compared them to
  data exported by the Windows game, using both authored maps.
- Added Android test tooling and controller/touch-overlay policy tests.
  No change to the installed Windows candidate or release packages.
- The Android renderer, gameplay, menus and offline saves are not yet an
  installable APK. See [Android parity](ANDROID_PARITY.md).

# Death Hand Lite 0.1.3 (Windows candidate)

- Normal desktop launch no longer opens a command window. The Rust launcher
  shows a Windows error dialog if it cannot start, and diagnostic commands
  can still write to an existing terminal or redirected output.

# Death Hand Lite 0.1.2 (Windows candidate)

- The Windows launcher requests a high-performance graphics adapter before
  OpenGL context creation on NVIDIA Optimus and AMD switchable graphics.
- Added `--gpu-info` to report the actual OpenGL renderer without starting a
  match. Windows per-app graphics preferences are not modified or overridden.
- GPU preference affects OpenGL presentation. This does not move the legacy
  world renderer or simulation to the GPU or guarantee an FPS improvement.
- Setup can default to a local per-user install on PCs with no ready D:
  drive. Matched source includes the locked crates and an offline Cargo
  registry index as well as the maps and assets; no developer cache is needed.
- New Lite-only red handprint launcher badge for the desktop shortcut and
  installer. The planned APK will use a version of the same master artwork.

# Death Hand Lite 0.1.1 (Windows candidate)

- Began replacing the Windows shell with Rust before Android work.
- Exported Windows-resolved rooms, per-cell materials, ceiling/sky
  decisions, door footprints and Colditz facade coordinates.
- Added a Rust validator and Windows OpenGL 3.3 surface inspector.
- Added the Rust-owned gameplay window, OpenGL presentation, keyboard,
  mouse and controller adapters. The existing engine returns the complete
  first-person frame and remains responsible for Windows gameplay rules,
  maps, saves, profiles, UI drawing and offline economy.
- Deferred unrelated texture prewarming at startup, keeping original
  shipped asset files and layout. No FPS gain is claimed without measurement.
- No APK or public package promoted.

# Death Hand Lite 0.1.0 (reference candidate)

- Forked the original Windows C# engine at
  `ac1208a37da0b287b04df22983dafc3ceed2f5e1` (Death Hand 0.437).
  The independent original source and the unrelated Revamped project are unchanged.
- Offline local profiles and private progression. Access PINs are optional
  and are saved as salted PBKDF2 digests. No online account or server is required.
- Offline solo and two-player split-screen Zombies and Deathmatch. Split-screen
  requires two XInput controllers; mouse/keyboard remains available in menus.
  Added controller-loss pausing and removed WAN discovery and update polling.
- Configurable bot counts and skill, plus survival revive and loot toggles.
- Competitive Zombies counts unspent wall-buy points for the two human seats.
  Equal balances tie. Both display their own live kills, score and balance.
- After Action presents each participant individually, including bots. Four
  active human seats are still pending; the result list is not limited to two.
- All-time and weekly Local Records include bot profiles and their completed
  runs. The Humans Only switch hides them without deleting any results.
- Rank by total score, kills, or best wave. Player records split activity by
  map and mode and show available combat stats and recent runs.
- Profile achievements unlock once and are announced to the earning player.
  The local leaderboard's player and bot detail screens show earned awards.
- Redesigned menu navigation and added MelodiumHouse.com to Credits.
- Local bot-operated Mining Farm; private match Score Points and atomic local saves.
- Added an attribution-only license for first-party files and copies.

Android and hosted Exploration SMP are not part of this Windows candidate.
No performance-number improvement is claimed without a like-for-like measurement.
