# Death Hand Lite launcher badge

The master PNG was generated with the built-in ChatGPT image tool. It is
the canonical artwork for Windows and the planned Lite Android launcher.
The original Dead Signal icon files are untouched.

Design prompt: A clearly readable red five-finger handprint in a worn
antique-brass containment ring over dark industrial gunmetal, front-on,
high contrast, no text, no gore, and no decorations outside the badge.

Run `Export-LiteIcons.ps1` on Windows with PowerShell 7.4 or later to
regenerate the desktop ICO and planned Android foreground from that PNG.
The ICO contains 16, 24, 32, 48, 64, 128 and 256 pixel images. Use it for
the Lite launcher shortcut and installer only. For the working checkout,
point `Installer/New-LiteDesktopShortcut.ps1 -Launcher <path>` at the
Rust launcher placed beside `DeathHandLiteEngine.exe` and the game data.

## Planned Android use

Use the `Android/death_hand_lite_adaptive_foreground.png` as an unmasked
432-by-432 `drawable-xxxhdpi` foreground. Pair it with a solid `#111111`
background in `mipmap-anydpi-v26/ic_launcher.xml` and reference that
resource from the *Lite* app manifest. Produce the legacy launcher
densities from the same master. Verify circular and squircle cropping on
an actual launcher before delivery. This resource does not create an APK
or change the original Android build or app identity.

Reference: [Android adaptive icon design](https://developer.android.com/develop/ui/compose/system/icon_design_adaptive).
