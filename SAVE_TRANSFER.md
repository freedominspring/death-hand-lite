# Death Hand Lite save transfers

**Unified Rust development builds:** New portable `.dhlsave` files work
on both updated platforms. Choose Saves on Windows or Profiles on Android.
An all-profile Android restore replaces local careers and the shared farm;
export a copy first. On Windows the import opens a separate career. For
individual imports, shared assets stay behind. Keep the original Windows
export: it may contain older platform-specific data without a mobile view.
An older Windows save must be imported and re-exported by the new Windows
game before moving it to Android. Older installed versions cannot read the
new archive. See UNIFIED_ENGINE.md for the compatibility checks and limits.

**Moving an earlier Windows Lite career (development):** When the installed
Rust game first starts with an empty career and finds earlier Lite profiles,
choose **Bring over Windows Lite profiles**. Review the names, then select
**All profiles and farm** for a complete copy, or mark profiles individually
and select **Selected profiles only**. Confirm the new career. Cancel is
selected first. **Start fresh** leaves the previous game untouched. The same
copy option remains under **Saves > Import earlier Windows profiles**.
Your earlier copy does not receive progress made in the new one.

On Android, let a restore finish before closing the game. After an
interruption the updated app checks for an unfinished import before opening
your profiles. If it reports pending recovery, check free storage and reopen
Lite. Do not clear app data or uninstall to resolve a failed import.

When importing selected players, older device-wide ADS, look speed,
volume and mute preferences follow the imported profile. Explicit player
settings take precedence. Other players keep their own settings. The
unified builds translate 35 keyboard actions when both devices support
the key. They also translate swaps within A/B/X/Y and the two stick
clicks. Device-only keys, shoulder buttons, D-pad actions and special
chords keep their own layouts. Use the `.dhlsave` extension so the
receiving file picker can find your save; renaming a new Windows export
no longer changes what's stored in the file.

Android names keep the same uniqueness rules when imported into the
Rust Windows game. ASCII letter case alone cannot distinguish profiles;
accented letters can. A player who uses a bot's display name still has a
separate career. Importing just that player does not copy the bot's matches.

**New matches in the unified builds:** Match history travels with each
human or bot. It includes damage dealt and taken after armor, downs,
revives, heals, health restored and waves cleared while alive. Older
matches only show statistics that were actually recorded. Importing
history does not award XP or points a second time.

**Moving from earlier Windows Lite on the same PC:** Close the old game.
In the Rust build choose **Saves > Import earlier Windows profiles**.
Review the names, then choose a full import to keep shared assets and bot
careers, or select just the humans you want. Confirm the new career. The
old Windows store is never written. Use **Switch career** to return to
your earlier Rust career. Export the imported career to move it to
another device. If the game reports an interrupted or damaged save, keep
the original files and use a known good export instead.

**Match history in the Rust preview:** The team and result belong to the
player in the original match, not to their new player number. Moving only
the second player does not switch their recorded Blue matches to Red.
Shot counts refer to logged discharges for that player and match. No
action log means the count is unknown. An undated match is not a new
weekly result. Missing historical fields cannot be reconstructed.
Where recorded, the portable file also carries match XP, elapsed time,
damage dealt and taken, downs, revives, heals, HP restored and waves
survived. This history never pays out a second time. The old editions
will not preserve newer details if they write a new export.
The shared data in a new export has a 48 MiB limit, including on Windows.
Keep the original if a transfer fails. Do not delete or edit an older save.

## Original editions through 0.1.33

From Profiles, choose **Export All Profiles**. The platform file picker opens
in Downloads by default (Android's picker may remember a recently selected
provider). A single `.dhlsave` file represents the installation's careers.
Move it to another device on the same platform and choose **Import Save**.
Windows and Android saves are intentionally not interchangeable.

Starting with Android dev61, a profile selection preview reads the roster,
not the full action history into memory. Keep the app open until the transfer
reports success or failure. Schema 3 stores rule, team, outcome, headshots and
buys where known. Older 10-column run records stay readable without inventing
these values. Windows will try the last valid local backup before treating an
existing career as unavailable. If both files fail validation, preserve both
and use a known-good export; do not overwrite them with a new profile.

- **Import selected:** choose one or several people. Keeps current profiles
  intact and imports the selected careers, settings, achievements, PIN
  verifiers and match history. Name conflicts stop the import without
  overwriting. Shared farm GOLD, miners, cards and listings do not merge.
- **Restore all:** explicitly replaces the target installation's profiles,
  history and shared farm with the selected file. Export the target first
  if you might want to return to it. This is an offline snapshot, not sync:
  editing on two devices does not cause those careers to merge later.

Treat the file as private. It contains profile information and optional
salted PIN verifiers, not the plain PIN. Windows excludes server credentials,
trusted connection fields and per-install audit secrets. There are no real
profiles or credentials inside distribution packages.

## Match events

Stored history includes each recorded run and existing statistics. Windows
now includes timestamped human shots, including misses and both split-screen
seats, and tracked objectives, purchases, pickups and door events. Windows
0.1.11 also records reload start/ammo commit, released throws, melee, jump,
vault, slide, stance, weapon switch, amulet casting, Deathmatch deaths and
respawns, and support activation. Android dev47 adds explicit reload commit,
throw, melee, weapon switch, amulet start, death and support events. Android
includes timestamped human shots, hits, kills, recorded control actions,
reloads, wall-buy purchases and upgrades, optics, stations, repairs, doors
and pickups. Android dev39 and later stores the actual UTC epoch milliseconds
at the action, alongside the active match clock, and flushes pending actions
on a normal match end or leave. Prior Android dev38 records used the match
clock to estimate UTC; they are still readable. Windows uses UTC ISO-8601.

New match logs use `wall_buy` for a weapon purchase and `wall_ammo` for a
refill. Only a weapon purchase increases the weapons bought counter. Older
logs may use `wall_buy` for both actions.

Old matches do not gain events the game did not record. These files are not
replays: they do not timestamp every movement frame, enemy/bot action, button
held, menu navigation event or every computed shotgun pellet. Windows records
the weapon-round discharge, and Android links hit and kill events by match
time. In-progress matches are not resumable on another device. Current
transfer limits are 64 MB on Windows and 48 MB on Android; exports fail
explicitly over the limit instead of silently cutting history.
