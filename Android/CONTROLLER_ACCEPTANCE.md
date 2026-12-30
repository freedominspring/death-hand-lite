# Windows Lite / Android Lite controller acceptance

Compare with **offline Windows Lite 0.1.3**, not the original server editions. A button existing on a screen is not a pass: navigate to it, operate it, verify what changed and get back without touching the display. Never use a real person's profile, market item or PIN for a destructive test.

## What to try

| Section | Controller-only route | What a pass looks like |
| --- | --- | --- |
| Play | Change sections with LT/RT or LB/RB. Move with the stick or D-pad; center it. Open Controls with Y, return with B; open Status with X. | Exactly one row has focus. It stops moving on release. Back restores the original action. |
| Split Screen | Choose a second profile. Pick a map, mode and loadout. Start with two controllers. Disconnect both, reconnect in reverse order, then resume. | Two distinct profiles. The surviving pad cannot take over the missing player. The returned pads operate the correct seats. For replacement controllers the OS cannot distinguish, P1 confirms with Start. |
| Farm | Use a disposable operator with earned score. Buy and list a miner, cancel a withdrawal, then confirm a withdrawal. Open ledger history. | Cancel leaves the listing active. Confirm returns the same miner to inventory; its power replaces the asking price. A displayed fee estimate is not a deposit. |
| Records | Change period and player filter. Open a ranked player, select older runs, inspect an entry and return. | Period, player totals and run details are legible. Selecting a profile opens that profile's record, not the active operator's. |
| Profiles | Open the new profile form. Enter one letter, disconnect and reconnect, then enter another. Test setting and removing a disposable PIN. | The first letter survives; one A press enters one new letter. Neither a PIN nor test saves belong in shared evidence. |
| Settings | Change and restore one controller binding and one keyboard binding. Toggle hints off and on. Enter Help, read a long page with the right stick and back out. | A, B and menu shortcuts keep working regardless of gameplay binds. Scrolling detail does not move the selected action. |
| Match / awards | In either seat, tap Select for the map; hold it for standings. Pause with Start, edit controls, then return. In a finished match move through awards, standings and Continue. | Map and standings belong to the requesting seat. Pause affects the match. Results navigation never needs a touchscreen. |

The automated equivalent uses a disposable offline Android guest and independently registered input devices. See the candidate's QA report, guest log, screenshots and XML; some controls use a seeded profile or instrumented results screen. This does **not** establish that every menu row or every Bluetooth controller has been exercised.

## Real Galaxy S22 sign-off

1. Record APK version, Android version, pad models, connection type, game render scale and frame cap. Install the signed candidate **as an update** to the Lite package; do not uninstall or clear data. Use disposable operators.
2. With one Xbox pad already connected, cold-launch. Check all six top-level sections, both sticks, D-pad, triggers, shoulders and A/B/X/Y. Confirm a single press moves only once. Try the menus with the phone in the orientation and font size you actually use.
3. Start Bunker solo. Check simultaneous move/look/fire and listen to the mix. Gameplay touch controls should minimize on connection. Manually show them, background/resume, then disconnect; check the on-screen controls remain usable. Reconnect and check the toggle again.
4. With two separately paired pads, run Colditz split. Swap start order and repeat the reconnect test above. Confirm each seat owns its aim, map, standings, score and bindings, including when one pad loses power. One real pad cannot validate this.
5. Play a sustained busy two-seat session. Record run length, frame pacing early and late, system temperature warnings and observable hitches. A short SwiftShader result is not a substitute for a phone result.

## Deliberate differences and open checks

- Windows opens Settings at Audio and has desktop window/display choices; Android opens at Controller Layout and uses the system display. Android uses a detail pane in landscape when space allows, and a scrollable single column when it does not. Native Android dialogs and touch target sizes are not intended to be pixel-identical.
- Both the Windows reference and this candidate are offline. Two-seat split is the tested multiplayer scope. Do not promise online play or four simultaneous local seats from these checks.
- Authored terrain/collision comparisons and controller UI tests do not establish identical lighting, every animation, audio balance, Bluetooth driver behavior or sustained phone performance. Keep each as a separate acceptance claim.
