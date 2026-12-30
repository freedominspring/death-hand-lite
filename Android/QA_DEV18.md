# Android Lite dev18: split seats, held controls and the Bunker spawn

Offline Android candidate, December 7, 2026. Reference: Windows Lite 0.1.3
at ec7017bf8075f0b35abb3bf40493a468ce143589. Windows and the original
editions were not updated. Runtime revision: 1c2755129a00a9b8ee87bdd4bf491f55ce6ff7fb.

## What changed and why

- The Bunker supply case has a rotated footprint. A free map cell alone
  did not guarantee a free player or camera position. Android now checks
  the actual footprint when placing split players, moving and backing a
  shoulder camera away from its owner in survival. This does not introduce
  survival furniture into deathmatch. Colditz retains its authored start.
- Android input IDs can change after unplugging a pad. Reconnect the
  previous device to its seat using its descriptor and surviving device IDs;
  when two pads cannot be distinguished automatically, P1 presses Start
  to reclaim the first seat. Do not infer identity from connection order.
- The left stick and hat now scroll menus while held, even if Android
  sends just one non-neutral sample. Centering, changing focus, unplugging
  or leaving the app cancels the repeat. The menus and dialogs share this
  behavior; movement in a live match is not a menu repeat.

## Repeat the checks

Use Android/Test-Emulator.ps1 with the candidate, its QA instrumentation
APK, the previous signed build and a new disposable guest. Test-TwoPads.ps1
registers two OS-level uinput devices with distinct IDs and descriptors.
The test uses the controller to change and restore bindings, browse older
records, equip and list items, switch split cameras and reconnect. No user
profile or real save is needed. The emulator uses airplane mode.

Compare the actual loaded frames, not just the loading screen, using
Android/tests/peer_review.py. Compare both viewports before and after moving
P1. SurfaceFlinger intervals are short presented-buffer samples only; do
not infer sustained phone performance or Bluetooth behavior from them.

See the verification results below for which tests actually ran. The
original desktop reference can itself exhibit peer overlap; duplicating
that specific defect is not an acceptance requirement.

## Verification results

The offline x86-64 guest installed dev18 over dev17. It loaded survival
and deathmatch on both maps in solo, and regular Zombies, competitive
Zombies and deathmatch on both maps with two seats. Both shoulder views
were clear of the supply case; after P1 moved, P2 could see them at a
smaller scale in depth on both maps. The left/right inputs, Back, release
of held scrolling, remapping, numeric price entry, results and return were
exercised. Replugging both virtual pads in reverse order restored the same
two owners. P2 then opened its own scoreboard. The profile/PIN, mining,
fee, award, repeat-run and save/reopen instrumentation passed.

Short emulator samples (126 frame intervals each; times in milliseconds):

| Map and seats | Median | 95th percentile | Max |
| --- | ---: | ---: | ---: |
| Bunker solo | 16.58 | 19.07 | 22.22 |
| Colditz solo | 16.82 | 19.20 | 27.17 |
| Bunker split | 16.73 | 27.64 | 43.84 |
| Colditz split | 20.67 | 37.20 | 58.41 |

APK: 133,657,741 bytes, SHA-256
148B811BBA6DCFD02822129CA483D441BB3EEF6ACD2CA434D3A8DE9DA7661D07.
Source: 724,378,679 bytes, SHA-256
D0953C57B87BCF54D64E6B416710870BDC1398F9B8056BDF9163DFF571C0CD94.
The APK has the same development signer and app ID as dev17; it is an
Android-only private checkpoint. Both map comparisons, six menu comparisons
and the four raw timing samples are included with the visual QA.

A clean build from the 1,785 explicitly inventoried source inputs matched
all 416 original APK entries by name and SHA-256, including both ABIs and
all 410 runtime files. Rebuilt outer APK SHA-256:
11FF290027ED5B06E2628D6ACD3F3666D16957E047702B9AB51460FBC56078A3.
APK container bytes need not be identical for the entries to match.
