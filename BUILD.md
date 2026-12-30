# Build, Release and Restore

### Standalone Rust candidate

Use the unified feature for this paired build, not the legacy launcher below.
The C# compiler is used by the asset exporter and Windows installer only.
Use PowerShell 7.4+, Rust 1.99 MSVC, Visual Studio C++ Build Tools, .NET
Framework 4.8, JDK 17 and the SDK/NDK listed in Android/Build.ps1. Use
the bundled offline Cargo cache as described below. Paths are examples:

```powershell
./RustShell/Export-GameData.ps1 -StageDirectory D:/scratch/lite-data
cargo build --locked --offline --manifest-path RustShell/Cargo.toml --release --features unified
./RustShell/target/release/death-hand-lite-shell.exe --play D:/scratch/lite-data/data D:/scratch/lite-profiles
```

The example assumes the default Cargo target directory. For a full pair,
build Android first using Android/Build.ps1 and an external signer. Match
its revision, build number and source archive, and use the Android folder
of the verified setup ZIP as the companion directory. Run
`./Installer/Build-LiteRelease.ps1 -Unified -TestInstaller -AndroidBundle <directory> -OutputDirectory <new-directory>`.
See UNIFIED_ENGINE.md and SAVE_TRANSFER.md for the isolated test and
transfer procedures. Neither real profiles nor signing secrets ship here.

### Historical two-process path

Use Windows 10/11, .NET Framework 4.8, PowerShell 7.4+, Rust 1.99 MSVC
and Visual Studio C++ Build Tools. The installed game needs no server or
external asset download. The Rust build uses Cargo.lock; warm its crate
cache once or restore the vetted matching dependencies for an offline build.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Client/build_local.ps1
.\Client\DeathHandLiteTest.exe --lite-selftest
cargo build --manifest-path RustShell/Cargo.toml --locked --offline
.\RustShell\target\debug\death-hand-lite-shell.exe --play "$PWD\Client\DeathHandLiteEngine.exe"
```

Run `Installer/Build-LiteRelease.ps1 -TestInstaller` to create and test the
setup and direct-play packages. Package from a clean, committed Git checkout or an unmodified
source export verified against its included manifest. The source archive
in each package records the commit and upstream identity.

For a Git checkout, `cargo fetch --locked --manifest-path RustShell/Cargo.toml`
populates the full crates.io cache before an offline package build. In the
exported source, run `RustShell/Restore-CrateSources.ps1 -CargoHome <new path>`
and point `CARGO_HOME` there to compile without a network or developer cache.
This restores a local Cargo registry from the bundled index and `.crate`
archives, checked against `Cargo.lock`.
The release manifest records runtime and source hashes; Git tags identify
the exact commit. Generated binaries, personal saves, packages, and
test data are excluded from Git. Rebuild old releases by checking out their
tags separately rather than keeping another copy of every ZIP.

The Windows launcher requests high-performance graphics before it opens
OpenGL. In PowerShell run `& Client/DeathHandLite.exe --gpu-info | Out-Host` to print
the actual renderer. If Windows selects an integrated adapter, use Settings
> System > Display > Graphics, add the installed `DeathHandLite.exe`, pick
High performance and relaunch. Use the launcher, not `DeathHandLiteEngine.exe`.

Do not publish an unqualified candidate. Test setup with and
without the source choice, two installed copies, upgrade, uninstall with
save retention, both maps and both match types, and physical controller
input before promoting it. Keep cloud storage delivery separate from live itch.io
publication. Compare SHA-256 after copying; local verification is not proof
of cloud synchronization. User may amend, override, pause, or resume the
release rules; record the exact later instruction and its scope.
For Windows releases, pass -AndroidBundle <directory> to
Installer/Build-LiteRelease.ps1, pointing to the matching private APK and
source ZIP (or the Android folder extracted from the setup ZIP). Their
immutable hashes are in Installer/android-companion.json. The Windows
regression suite needs Python 3 on PATH; a player does not need Python.
