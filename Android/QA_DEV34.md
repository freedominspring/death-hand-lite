# Android Lite 0.1.5-dev34: map resource audit

Compared the bundled Android resources and their runtime call sites with the Windows Lite 0.1.5 authored Bunker and Colditz content. This is an Android candidate, not a Windows or public release.

| Area | Finding and correction |
| --- | --- |
| Wall buys | Five Bunker panels and six Colditz panels: pistol, shotgun, SMG, rifle, AK-47, Webley, Sten, MP40, Lee-Enfield, Kar98k and Thompson. Export the Windows dedicated art by weapon ID and bind the load-time texture by that ID. Keep the authored wall face. Seven plates had static numbers incompatible with current prices; retain the weapon illustration and use the actual buy or refill prompt for prices. |
| Ammo case | The Bunker case was drawn using the generic wood texture. It now uses the Windows AMMO face, side and lid. Colditz inherited the Bunker case coordinates inside rock, so on Android it is now on open ground at (44.5, 35.5) in the Inner Courtyard. The Bunker location and station prices are unchanged. |
| Mystery Box | Interaction existed but the object was not drawn. Export the Windows box textures and dimensions and draw the model at the authored location on both maps. |
| Quick Reload, power and traps | Use the authored wall placement when provided, and the normal or purchased perk image for the active seat. Restore power and trap off/on indicators, including room checks. |
| Floor objects | The Colditz shard no longer has an opaque checkerboard; it uses the Windows alpha cleanup and is drawn on a grounded crystal mesh. Colditz furniture uses the Windows attic material instead of a generic crate crop. Deathmatch drops use the held weapon texture on the ground rather than a wall panel. Throwable projectiles use the corresponding pickup art. |
| Other checked families | Both scene exports and primary texture atlases were unchanged. All 99 Bunker and 23 Colditz prop placements resolve to an exported frame. The build still verifies the complete Windows sound file set byte-for-byte and every enemy art entry. This was not a hands-on audit of every sound trigger or animation. |

**Installed GLES verification.** On an isolated offline API 31 x86-64 emulator, loaded the signed APK and rendered each wall panel from its authored wall side, with a texture-on/texture-off comparison to prove that it contributed visible pixels. All 11 passed. Two distinct supply cases per map were visible in solo and split. Both maps contributed zero supply-case pixels in Deathmatch. Nineteen captures were produced. The diagnostic test changes only a temporary camera spawn in a copy of the packaged scene; it does not mutate the shipped map file. Reproduction: `Android/Test-Emulator.ps1 -MapArtOnly` with the APK and matching QA instrumentation. The first emulator boot timed out before install. A separate guest with more boot time completed the tests.

**Remaining limits.** Windows itself authors the same image for Armor and Max Ammo; this port retains that shared source assignment. Perk, switch and trap state selection was checked in code and their frames in the package, not every interaction under physical gameplay. No physical gameplay or controller claim.

Runtime revision: `fd57cec0114e5c6868876c3b6a71bb3b28b81c32`. APK SHA-256 `98653058240601E15CADA414029D238541A38574CA25D2121527AE1C81675DEB` (147,499,437 bytes), matching source ZIP SHA-256 `8DB6ADA70DF565FC2511359AC7CFDD449D1B2F3FADE2B49006B38FAEEEB50894` (724,499,512 bytes). Local release hashes do not prove cloud sync.
