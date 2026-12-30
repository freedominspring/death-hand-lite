# Android dev25: Windows-style menus, controller continuity and Colditz courtyard

Private candidate. Compared against offline Windows Lite 0.1.3, ec7017bf8075f0b35abb3bf40493a468ce143589. The desktop executable and the original editions were not changed.

## What actually ran

- Installed the signed APK over dev21 on a disposable, offline Android 31 x86-64 emulator. Its application log records ten scene configurations: on **each** map, solo survival and deathmatch, plus two-seat survival, competitive survival and deathmatch.
- Navigated Play, Split Screen, Farm, Records, Profiles and Settings with virtual controllers. Changed and restored Jump, selected operators and classes, set and removed a disposable profile PIN, equipped a card, listed a miner, opened the withdrawal dialog and cancelled, opened older transactions and run records, and returned from the award carousel. Completing a withdrawal was not tested through this dev25 UI.
- Hid all six controller prompts and restored them. Q/E, Controls and Status shortcuts were tested separately. A 568x360 layout retained both seat summaries, readable scrolling and access to controls. Unplugging both pads paused split play; reconnecting them in reverse order restored the same two seats.
- Entered a letter on the gamepad profile keyboard, removed the devices, reconnected them, and entered the next letter. The original text survived. In the initial run the QA harness selected an existing account during window resize. The repeated run selected the new-profile row by verified controller focus. The exact supplemental runner is included separately from the original build source.
- Passed 14 Rust unit tests, 2 arena/presentation tests and 1 Windows geometry comparison covering 50 Bunker and 150 Colditz cameras. Career/economy and result-navigation instrumentation passed. Award-screen instrumentation is not evidence of playing every match to its natural conclusion.

## Visuals and timing

The castle export supplies the original per-face UV coordinates and shade for 821 surfaces. Mean 8-bit brightness in corresponding masonry samples from the two split viewports was **58.09 / 58.37**, up from **26.45 / 26.19** in dev23; Windows measured **57.90 / 48.46**. These are actual, separately timed screenshots, not a claim of pixel identity. The visual archive includes paired menu and peer views, the captures behind the measurements and the input logs.

The controller-focused Play screenshot comes from the first run of this identical signed APK. Other menu sections, XML input assertions, map images and timings use the full rerun. Each timing is a brief 126-interval SurfaceFlinger sample, in milliseconds. Shared host load is not controlled; these are not benchmarks of a Galaxy S22.

| Scene | Median | 95th percentile | Worst |
| --- | ---: | ---: | ---: |
| Bunker solo | 16.47 | 19.73 | 27.30 |
| Colditz solo | 16.94 | 22.49 | 37.66 |
| Bunker split | 19.36 | 36.87 | 68.55 |
| Colditz split | 28.19 | 38.24 | 51.76 |

On a separate disposable guest, the installed GLES renderer was captured with one effect at a time enabled and disabled. Differing pixels (Bunker / Colditz): corpse 146 / 20, blast 321 / 94, impact 380 / 6. All twelve actual images are in the evidence ZIP. These small-region checks establish visibility, not identical animation to Windows.

## Rebuild and remaining differences

APK version code 25; application ID `com.melodiumhouse.deathhandlite`; original development signer SHA-256 `199EB7E35AFE0DFA452FFE3E49D9972B8C10220BDD7AE439440AB88F90C1E623`. Source revision `f7c8607698d48e083de0040d61fd8ab671702529`. Independent compilation from the extracted source reproduced **all 431 APK entries**, including both native ABIs and the runtime assets. The signed outer container is not byte-for-byte reproducible.

| Artifact | Bytes | SHA-256 |
| --- | ---: | --- |
| Tested APK | 134314080 | 0CD85A5BEA5C9B31C882B70BEF426D803E9D3F45E788CB66F9132A1558321F6B |
| Rebuildable source | 724413919 | F88251EB7C588AF442563FD673C1E3F1BF68FF4CFF78E7261906EFF2950EBAFB |

Not claimed: full Windows keyboard customization and movement, identical secondary-dialog layout, identical animation or lighting, physical Bluetooth controller behavior, sustained phone performance, cloud sync or public release.
