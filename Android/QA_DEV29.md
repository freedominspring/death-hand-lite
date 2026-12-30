# Android Lite 0.1.4-dev29: touch and Windows parity

Runtime commit: `9a69b66a0e1baf66e6dd0fe594249822bdaa340c`. Windows reference: offline Lite 0.1.4, unchanged. This is a private test build.

| File | Bytes | SHA-256 |
| --- | ---: | --- |
| Signed APK | 143889932 | `5888d97f015f69559cdb25dc6a8bd9cfd383d74b25859e46be117faf495b7654` |
| Matching source ZIP | 723642720 | `9496e7b239aa5b9715c9ac4c4ce4bed8361f4566b622f0f811c86f8fbe00fac9` |

## Evidence

- Both authored map exports passed the 17 host Rust tests, including guard weapon roles, movement and stance penalties, hit feedback, collision, two-seat ownership and actor rosters. The build compares the exported roster to Windows before packaging. Both maps are 86 by 58 cells.
- The JVM ran the same production input classes used by the Android activity. The check verifies per-owner settings, migration from global preferences, mouse gain and ADS slowdown, outlier rejection, sprint arming at 30/60/120 Hz, movement direction, hysteresis and cancellation. It uses an in-memory preferences adapter; it does not simulate an Android touchscreen or a Bluetooth controller.
- The Windows media comparator checked 280 audio files by hash, plus 296 directional frames for 13 Bunker and 24 Colditz actors. Frame alpha matched exactly; RGB differed by at most one quantization level. This is not proof of audible or visual parity in every gameplay sequence.
- Signed for ARM64 and x86-64. In-place upgrade from dev28 verified on ARM64. No physical gameplay claim.
- The source contains 1,807 committed inputs checked against Git blobs and individual SHA-256 hashes. It contains the source, assets, build/test instructions and revision, not a signing key or personal save.
- Independent build from a fresh extraction of this exact ZIP produced identical contents for all 690 APK entries. Private deliverables on D were rehashed after staging. The pair needs 867,532,652 bytes before filesystem overhead. The local cloud storage volume did not have room for both, so neither previous cloud storage file was replaced and no cloud sync is claimed.

## Hands-on checks still needed

On an available phone, hold forward for about a third of a second, check the sprint arc and actual movement, fire while dragging and moving with the other thumb, then release each thumb in both orders. Try manual Run and disabling drag-to-aim. Pause or interrupt a held gesture and verify it is not active when returning. On two Xbox pads, use different ADS preferences, reconnect both and complete the results flow. Compare lighting and animations and measure sustained frame times in two-seat Colditz; a host test or successful S25 install does not settle these questions.
