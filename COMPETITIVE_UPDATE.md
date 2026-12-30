# Offline Competitive Update

Reference: Riposte: Frontline, BenDBSS, commit
`31ca050d8ce59f4885c01a3237f68cdf186c9b60`. The main areas reviewed were
`src/09i-modes.js` (mode and score boundaries), `07-bots.js` and
`07d-squad.js` (squad identity and roles), `08b-killstreaks.js`
(finite rewards with counterplay), and `06i-armes.js` and
`06r-arsenal.js` (armory). No Riposte runtime, branded assets, or
non-MIT assets are included.

## Current Candidate

- The fourth Deathmatch rule is Hardpoint. A clear floor zone rotates on a
  45-second clock, one unobstructed team's presence earns 1 point per second,
  and the target is 120. A contested zone earns nothing. Bots navigate to
  spread-out positions around the objective once an engagement ends.
- The offline Deathmatch rules include personal 5/7/9-kill support rewards. UAV samples enemies as its beam passes; airstrikes open the operator's map and spend the reward only on a confirmed floor location.
  UAV has a 12-second private map scan, Airstrike is a single delayed blast,
  and Helicopter is a finite off-screen barrage. Both maps and individual
  seats use the same trigger rules. Bots do not call support in this update.

- Both team rules now deploy six players per side in compact groups on
  clear floor. The placement prefers covered, separated starting areas.
  Team Deathmatch uses this formation only for its opening; Search and
  Destroy uses it at each round start and switches sides with the roles.
  Each viewport identifies its team, and visible opponents and allies
  have different shapes and colors. Live markers do not disclose actors
  behind terrain and do not appear in Free for All or Zombies.
- Search and Destroy is a separate offline Deathmatch rule for solo with
  bots or split-screen. Teams alternate attack and defense; first to four
  rounds wins. Round and armed-device clocks are 70 and 30 seconds. Use
  near A or B to start arming, or near the armed site to disarm. Moving away,
  being hit, or dying interrupts the action. Eliminated players wait for
  the next round; kills do not count as round wins. Bots move toward a site,
  fight opposing players or bots, and can arm or disarm while clear of threats.
- Deathmatch retains the offline solo/split routing, ten-minute timer,
  and separate player records. Free for All is first to 30 eliminations.
  Team Deathmatch also uses 30; P1 is Red, P2 is Blue, solo gets its first
  opposing bot on Blue, and further bots are alternated. Friendly hits
  do not award kills or damage. FFA placement bonuses do not apply in TDM.
- The seven add-on maps use their existing tile engine to add 16 opaque
  baffles each. No new rendering system, download or geometry is required.
  Added arena spawn selection penalizes visible opponents. Neither Bunker
  nor Colditz's layout or spawn algorithm changed.
- Named bots earn persistent profile and weapon/perk XP. Selected weapons
  use their own eligibility and carry through deathmatch respawn. They
  reuse the profile unlocks rather than inheriting P1's level. Old bot
  profiles remain readable. The previous XP thresholds through level 100
  and all existing weapon unlock ranks are retained; levels 101-105 extend
  the career curve without clawing back accrued XP.
- Android uses the main menu's focus controller for map selection. A new
  menu or modal does not act on the release from the button that opened
  it. Thompson art is cleaned before export; grounded Bunker fittings
  cannot blend away through source alpha.

## Armory Inventory

Riposte's 18 selectable guns: M4A1, MP5, L96A1, M1014, M9, AK-47, SCAR-H,
FAMAS F1, MP7, UMP-45, Vector, Dragunov SVD, Barrett M82, Remington 870,
AA-12, USP .45, Glock 18, and Desert Eagle.

0.1.17 retains the AK-47 and every original slot, including the generic
weapons. The other 17 have separate IDs, stats, levels and XP.
They reuse Lite's existing family animations and sound banks. The SVD,
L96A1 and M82 are excluded from Red Dot selection. Android receives the
same definitions in armory.tsv, separate from each survival rules file.
Survival appends them after the six authored entries for mystery rolls only;
they have no wall offers and are excluded from the survival class picker.
Keep IDs and order stable; indices 0-11 are pre-existing saved choices.

## Not In This Candidate

Distinct per-model artwork for the additions, expanded perks, further objective modes, bot
support use, four-human split-screen, and complete bot action history remain
open. Physical device/controller and sustained performance acceptance are
separate from deterministic rule tests.
