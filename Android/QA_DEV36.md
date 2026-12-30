# Android Lite 0.1.5-dev36: Wall-Buy Presentation

The initial reference build was dev33.
That build used old prices embedded in some artwork. Dev34 removed those prices,
but both builds stretched the artwork over the entire wall mount. The old test
proved the panel contributed pixels, not that its shape or label was readable.

- Fit the original artwork without cropping or stretching, accounting for the
  lens and each viewport. Keep the authored wall face, names and prices.
- Keep the existing interaction distance. Select the visible in-front panel
  nearest each player's aim instead of the nearest anchor. Prompt, purchase,
  refill, upgrade and optic use the same target; changing targets cancels a hold.
- Put the Thompson buy point in front of its south-facing sign. The first
  emulator candidate (dev35) exposed that the old buy point was behind the wall.
- Windows currently selects by distance and stretches artwork onto an authored
  rectangle. This Android correction deliberately differs in panel selection
  and presentation. No Windows executable, install or user data is changed.

## Reproduction

Run the Rust library tests with `DHLITE_MOBILE_DATA` set to the Android
build's `apk-assets` directory. The Bunker regression puts each split seat
closer to the wrong panel, checks the offered and bought weapons, points
charged at the authored rates, hold cancellation, wall and Deathmatch gating.

Run `Android/Test-Emulator.ps1 -MapArtOnly` with the signed APK and corresponding
QA instrumentation. It uses installed assets, measures texture-on versus
texture-off pixel bounds against the visible source artwork, waits for the
normal Wave 1 announcement to clear and reads the actual JNI prompt. Its
transaction fixture changes only the AK-47 price in memory to fit the starting
balance; successful and refused purchases use the real gameplay path and no
user saves.
