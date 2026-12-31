<img src="Branding/death-hand-lite-master.png" width="104" alt="Death Hand Lite red hand emblem">

# Death Hand Lite

An offline first-person shooter by **Joseph Leo Hickey III / Melodium House**. Play solo, bring in bots, or share a screen. Two human seats use separate profiles and controllers. There is no online server.

Survive waves in Bunker or Colditz, or play competitive modes including Team Deathmatch, Search and Destroy, and Hardpoint. In Competitive Zombies the points you spend also determine the winner, so a better weapon can cost you the lead.

## Play the preview

[Download Windows or Android from Releases](https://github.com/freedominspring/death-hand-lite/releases). Choose a named release asset, not GitHub's automatically generated source archive.

| Download | Getting started |
| --- | --- |
| Windows setup ZIP | Extract **all** files. Run `DeathHandLite-Setup.exe` beside the `data` folder. Installing the source is optional. |
| Windows itch.io ZIP | Extract all files. Start `Client/DeathHandLite.exe`. The complete Windows source is in `Source/`. |
| Android APK | Signed development candidate. The matching Android source archive is also inside the setup ZIP under `Android/`. |

Windows requires Windows 10/11 x64, OpenGL 3.3 and .NET Framework 4.8. Solo accepts mouse and keyboard or a controller. For split screen use two XInput controllers. [Controls and setup](README_FIRST.txt) · [Save transfer](SAVE_TRANSFER.md)

### December 30, 2026 preview

- **Windows `0.1.39+20261230T021239Z`** keeps a single window across the lobby and match and shows input-specific prompts.
- **Android `0.1.39-dev79+20261230T021239Z`** shares the character frame fixes. The signed package and independent rebuild were compared. Hardware gameplay checks were pending at publication.
- The Windows checks include isolated graphics and simulated inputs. This is not a two-physical-controller certification. [Full patch notes](PATCH_NOTES.md)

## Build and inspect

**Maintaining the game?** Start with the [developer handoff and regression checklist](DEVELOPER_HANDOFF.md). It maps earlier bugs to the code, tests and expected behavior on both platforms, and lists what still needs real-device testing.

For build instructions see [BUILD.md](BUILD.md), **Standalone Rust candidate**, and [UNIFIED_ENGINE.md](UNIFIED_ENGINE.md). Use a real Git clone for revision-aware packaging. The older launcher and historical QA notes are included for reference, not as the current run path.

For a new clone, populate the locked Cargo dependencies before the offline build:

```powershell
cargo fetch --locked --manifest-path RustShell/Cargo.toml
```

The Windows downloads include an offline dependency cache in the source. For Android see [Android/Build.ps1](Android/Build.ps1) and [Android/README.md](Android/README.md). Use your own external keystore and a separate test device or application ID for differently signed builds. The release signing key is not distributed.

This is a new public history. Historical revision IDs and test paths in the notes refer to prior development builds. The original runtime was built from revision `469913cd713a75000ba115b9ebfa16a1f87b4403`. The public snapshot replaces private examples in legacy C# UI fixtures and generalizes local QA notes. The shipped Windows executable, runtime assets and signed APK are unchanged. Package source manifests identify the public snapshot.

## Credits and feedback

[MelodiumHouse.com](https://MelodiumHouse.com) · [Report a bug or suggest an improvement](mailto:joseph@melodiumhouse.com)

Credit **Melodium House** or **Joseph Leo Hickey III** when redistributing covered work. Read the [attribution license](LICENSE.txt) and [third-party notices](THIRD_PARTY_NOTICES.txt), including the Riposte: Frontline reference. The project includes AI-assisted work. Third-party materials remain under their own terms; some inherited art and audio have incomplete provenance. Do not assume that the code license grants separate reuse rights to every asset.
