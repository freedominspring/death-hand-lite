# Death Hand Lite Windows candidate acceptance

For each paired build deliver the signed self-contained APK and exact matching
source ZIP, the setup ZIP (installer, payload and optional source), and the
itch ZIP (playable standalone plus full source subfolder) to the established
private cloud storage Releases paths. Include UTC build numbers, patch notes and
hash receipts. Compare against the original signed APK, never the rebuild.
Verify the installed candidate separately before replacing qualified files.
If a test build is requested early, clearly separate it with its matching
source and outstanding checks. Verify rollback and hashes before replacing only
the matching latest files. Distinguish local verification from cloud readback.
Check Xbox and keyboard prompts in the lobby, key remaps, low and depleted
ammo, interaction priority, reconnect, two seats, and pause/resume. Report
synthetic input checks separately from physical controller use.

Platform: Windows x64, .NET Framework 4.8, built-in C# compiler
14.8.10001.0. Original Death Hand PC revision:
`ac1208a37da0b287b04df22983dafc3ceed2f5e1`. The first release was Windows only. Current candidates are paired
Windows/Android releases; neither of the original editions is a target.

## Paired version and delivery contract

- Test only on an authorized device. Check the package, signer, version,
  compatibility and free space before a data-preserving upgrade. Record
  install verification separately from gameplay checks.

- Capture the release creation instant once in UTC: `(Get-Date).ToUniversalTime().ToString("yyyyMMddTHHmmssZ")`.
  Reuse that instant when rebuilding the same exact source. New releases must
  bump both base versions, increment the APK code, and take a fresh UTC stamp.
- Windows: `x.y.z+yyyyMMddTHHmmssZ` in Client/buildnumber.txt, VERSION.txt
  Release field, menu/credits, and the manifests. Keep the numeric assembly,
  Cargo, save/protocol and installer comparison fields numeric. Both ZIP roots
  contain the one-line buildnumber.txt. Use the itch.io butler option
  `--userversion-file buildnumber.txt` from the extracted itch directory.
- Android: `x.y.z-devN+yyyyMMddTHHmmssZ` in Android/buildnumber.txt and
  versionName; N = versionCode. The manifest BUILD_UTC, assets/buildnumber.txt,
  Windows stamp and release receipt must agree. Keep the package ID and signer.
- Record exact full labels in release reports; don't round or shorten them.
  Git history, source provenance and asset manifests are mandatory. Do not
  package private keys, profile data or QA installs.
- Verify installer and itch ZIP contents, disposable installs and offline
  source rebuild, APK and source rebuild, gameplay and controller regressions.
  Test mobile touch hold/release on both Horde maps; check open sky on nine
  maps and health bars in both views. Preserve the previous qualified pair
  until the new one is verified and recoverable. Refresh the Lite shortcut
  target only. Report cloud and physical-device testing separately.

| Check | Method | Evidence / gate |
| --- | --- | --- |
| Profile access PIN and private economy | `--lite-selftest` | Isolated test folders, no live account access |
| Score isolation, bot history, and achievement views | `--lite-selftest` | Duplicate match, cross-profile, and toggle regressions |
| Competitive points and participant cards | `--lite-selftest` | Synthetic human/bot match and GDI card rendering |
| Setup and clean source rebuild | `Build-LiteRelease.ps1 -TestInstaller` | Verify both ZIPs, extracted setup, installed gameplay, source-on and source-off, second copy, repair, save preservation, uninstall and offline rebuild |
| Physical keyboard/mouse and two Xbox controllers | Windows playtest | Untested until a human runs solo and split-screen scenarios |
| Both maps, full matches, and physical reconnect | Windows playtest | Untested; check kills, wall buys, points, viewport-local popup, and results |
| Four human seats | Not implemented | This candidate supports two independent human viewports |
| cloud storage | After qualification | Verify byte-for-byte SHA-256 locally; cloud sync is a separate check |

Do not promote this candidate to public release based on synthetic tests.
At a minimum, play Bunker and Colditz with two controllers, unplug and
reconnect each one in turn, check mouse/keyboard menus and solo gameplay,
and verify that a fresh install can open both maps offline.
