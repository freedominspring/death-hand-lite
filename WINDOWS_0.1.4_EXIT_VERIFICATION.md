# Windows Lite 0.1.4 private Windows delivery

Runtime revision: `3668c078feeafc8142c0cb39ceb8aad0c0d03bc0`. Normal menu Exit could dispose the form before deferred UI cache cleanup finished inside the tick. A deliberate engine shutdown also needed to be distinguished from losing a frame unexpectedly.

The existing desktop shortcut was preserved. Its Rust window and adjacent C# engine were updated together. Actual Windows tests covered window close, menu exit by keyboard and controller input, a negative missing-engine test, and solo and two-seat match entry on both maps. Controller events in automation are not a physical controller acceptance test. Setup integration passed, including an offline rebuild from its optional source using an empty Cargo home. No original Native or Local edition was updated.

| Verified private cloud storage folder file | Bytes | SHA-256 |
| --- | ---: | --- |
| DeathHandLite-Latest-Setup.zip | 1668886766 | B1A4A838748F1902E7F6EE5E7A3F95F67573FBBD754FE90963E60774885A5437 |
| DeathHandLite-Latest-Itch.zip | 1572979757 | 388C70CC743BD20524CF56585AF4E4561B4A154AA8474E32B4FA3840FBD8AB7D |

Both latest files were hash-checked after replacement. The installer includes its contemporaneous qualified dev27 Android companion and source; the Android-only dev28 work is a separate private delivery. Not an itch.io upload or a verification of cloud storage cloud sync.
