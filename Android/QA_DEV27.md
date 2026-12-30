# Death Hand Lite Android: dev27 private QA

Reference: offline Windows Lite 0.1.3 at `ec7017bf8075f0b35abb3bf40493a468ce143589`. Android app `com.melodiumhouse.deathhandlite`, version code 27. No Windows or original installation was changed.

## What changed

- Keyboard menu navigation now includes W/S, arrows, Home/End, Page Up/Down, Space/Enter and tab switching. Ctrl+Page Up/Down scrolls the detail pane independently. Form text goes to the dialog, not the menu behind it.
- Records shows the player's level, total score, best score, kills and runs beside each ranked row, including bot identification. This uses the same filtered result as the action that opens that profile. The Farm now shows a personal estimate of the next fee share and the number of due blocks; viewing it cannot issue a reward.
- A/Space can vault an eligible object on either authored map. The camera can lean without moving the other seat or the player's body. The tests used a real Bunker barrier and Colditz sandbags and rejected a blocked landing and a solid wall. Keyboard lean keys are remappable; loading old bindings preserves a prior custom assignment of J or L.

## Source and build

Runtime revision `ec10f208ad26f0da4daa8de095486ec894227cfe`. The following independently matched exactly by name and SHA-256 on rebuild: **431 APK entries**, including all **425 runtime inputs** and both ARM64 and x86-64 libraries. The outer signed container is not claimed to be bit-identical. Development certificate SHA-256: `199EB7E35AFE0DFA452FFE3E49D9972B8C10220BDD7AE439440AB88F90C1E623`.

| Artifact | Bytes | SHA-256 |
| --- | ---: | --- |
| Installed APK | 134375520 | 78248B83E483F198CB5E2222361C8E85CF082ABCFC206BAB761169AF8BEAE763 |
| Complete source ZIP (1,797 inventoried files) | 724432284 | 9FAC8D64C1C8522EA6BB2D0A7757F22660528A0E58B0AB8E67D475927555EAF1 |
| Independently rebuilt signed APK | 134375520 | 66C5F37A5A163F161ADDF57B19F6E1A9B02459AC0208F06083B91BE1777444B6 |

The initial disposable guest did not finish its ADB streamed upgrade. A fresh guest installed the **same bytes** over dev26 using an ordinary pushed APK and Android Package Manager; the package reported dev27. There was no uninstall, clear-data, different signer or application workaround. An install transport error alone does not establish its original cause.

## Verification boundaries

The 15 Rust library tests, two arena/presentation tests and the 200-camera Windows map comparison passed. On the installed APK, the career suite passed classes, independent profiles, PIN, replay-safe match recording, awards, mining, fee and supply checks. UI XML independently records the new keyboard first/last/page/select routes. The packaged reference tables cover game geometry, not full pixel equality.

There is no claim here of an actual S22 playthrough, real Xbox Bluetooth testing, sustained phone frame rate, public release or cloud synchronization. Windows display/window options, phone-sized adaptive screens and system dialogs differ by design. Windows and Android are not interchangeable saves.

## Installed results

The installed dev27 guest passed all ten configurations: Bunker and Colditz each with one-seat survival and Deathmatch, plus two-seat survival, competitive zombies and Deathmatch. Fifteen independent acceptance assertions inspected the recorded UI and logs. They cover bindings, an optional PIN, form text over disconnect/reconnect, bot difficulty, class discard/save/restore, the same miner through listing and withdrawal, detailed Records, seat reattachment and gamepad results/standings/return. Results used a disposable, instrumented match-end fixture; this does not mean ten complete matches were played to the final kill.

| Actual presentation interval, ms (126 intervals per sample) | Median | 95th percentile | Longest |
| --- | ---: | ---: | ---: |
| Bunker solo | 16.0 | 26.0 | 33.7 |
| Colditz solo | 16.4 | 26.2 | 348.2 |
| Bunker two seats | 16.5 | 20.2 | 35.6 |
| Colditz two seats | 18.0 | 35.6 | 38.4 |

These are short SurfaceFlinger samples from the software-rendered emulator. Colditz split costs more in this sample and Colditz solo had a real 348 ms outlier. No GPU/CPU cause can be attributed from these intervals; an attempted thread-level sample did not produce valid GL thread attribution. The independent GLES instrumentation produced 12 comparison images; enabling corpses, blasts and impacts changed pixels on each map. That is visibility evidence, not identical art or lighting. Check `WINDOWS_PARITY_LEDGER.md` in the supplemental QA and the real-device checklist for remaining differences.
