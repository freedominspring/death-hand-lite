# Rust shell migration

For the **2026-12-20 unified engine work**, start with
[rollback instructions](PRE_CONVERSION_ROLLBACK.md) and
[current status and tests](UNIFIED_ENGINE.md). The stages below are
historical notes on the initial launcher, not today's release checklist.

Scope order from the user: replace Lite's Windows shell first, finish
and test it, then port that shell to Android. Original Death Hand and
Death Hand Revamped are independent and remain unchanged.

The C# 0.1.0 build is the behavior reference, not a renamed Rust release.
Keep its source and assets at commit `8f5f263b9515f08c4f7112ca8ef7ffb1809ad6c6`.
The Rust 0.1.1 shell now has a Windows gameplay bridge; publication and
physical split-screen acceptance remain separate.
The original 0.1.0 setup staging was stopped when the user switched
to a Rust-first Windows release. No partial ZIP is a delivery artifact.

## Stage 1: canonical surface contract

Export the resolved room IDs, base tiles, daytime/nighttime material
indices, indoor ceiling versus sky, and authored door footprints by
running the existing renderer's C# queries. Also export the existing
Colditz world facade quads (not their projected rectangles or clipped
screen polygons). Rust validates and reads this binary instead of
replaying room selection, texture variants, tower creation, or facade
clipping rules. There is no separate Android copy of a room map.

The little-endian DHS1 format uses a four-byte magic, two i32 dimensions,
three f64 spawn components (x, y, yaw), three i32 counts (rooms, door
footprints, facade quads), and length-prefixed UTF-8 room IDs. Each
row-major cell records six i32 values (base tile, room index, day floor,
night floor, ceiling or -1, wall) and a u8 exterior flag. Each door is
four i32 values (x, y, width, height). Each facade stores four f64 XYZ
vertices, day/night ARGB, f64 shade, f32 alpha, f64 UV origin, and u8
material (stone/roof/gate). World x/y are horizontal, z is vertical.
Door state, exact wall heights, dynamic actors, and collision contacts
are later contracts, not inferred by this parser.

```powershell
$env:CARGO_HOME = 'D:\LiteQA\Temp\cargo'
cargo fetch --manifest-path RustShell/Cargo.toml --locked
powershell -NoProfile -ExecutionPolicy Bypass -File Client/build_local.ps1
.\Client\DeathHandLiteTest.exe --lite-export-surfaces D:\LiteQA\Temp\rust-parity-surfaces
cargo test --manifest-path RustShell/Cargo.toml --locked --offline
cargo run --manifest-path RustShell/Cargo.toml --locked --offline -- --smoke-window D:\LiteQA\Temp\rust-parity-surfaces\bunker.dhs
cargo run --manifest-path RustShell/Cargo.toml --locked --offline -- --smoke-window D:\LiteQA\Temp\rust-parity-surfaces\colditz.dhs
```

Rust 1.99 MSVC, Windows SDK/linker from Visual Studio 2022 Build Tools,
and PowerShell 7.4 or later for packaging and dependency restoration.
The lockfile pins all dependencies. Runtime build dependencies for the
Windows inspector are winit, glutin, glutin-winit, glow and
raw-window-handle; they retain their upstream licenses. Packaging takes
the exact archives (including transitive, target-gated packages) and
verifies their SHA-256 against Cargo.lock. Restore-CrateSources.ps1 in
the source bundle prepares a fresh Cargo home for an offline rebuild.

Smoke evidence: both maps decoded (Bunker 15 rooms/14 door footprints,
Colditz 9 rooms/8 door footprints/821 facade quads). Both rendered
nonblank color-coded layouts via OpenGL 3.3 on Intel Arc. This view is a
diagnostic overview. It is not a textured first-person map or a parity
signoff. The inspector borrows no existing game profile or user save.

Independent exports of both maps were byte-identical:

- Bunker SHA-256: `f7a0d8c5a916de9d9b7e6249ffc5b7d33b751a6d149afaf43b4477c76512103c`.
- Colditz SHA-256: `8b1bf0e50612c3676c68b4c5a90a4d6813fc232b1ffce96af812be88249ddcc2`.

The Rust decoder rejects mismatched versions, out-of-range room IDs,
exterior ceilings, solid spawns, and truncated/extra data. The Windows
prototype has not yet exercised input remapping, a full match, physical
controller disconnect/reconnect, or NVIDIA rendering.

## Windows gates

See [Android parity](ANDROID_PARITY.md) for the later portable geometry
checks, native Android test builds, and APK acceptance checklist.

1. Rust owns the window, OpenGL context, presentation, frame pacing and
   keyboard/mouse/XInput adapters. Start with two immutable map scenes,
   then add the actual frame and action interface to the existing engine.
2. Move gameplay-owned collision results, dynamic door/pickup state,
   sprites and audio intents through explicit contracts. Keep economy,
   profiles, PINs and save migrations owned by one engine state, not
   separately implemented by the shell. Do not call a static preview a
   runnable game.
3. Compare spawn, portal boundaries, facades, lighting and sprites against
   reference frames at fixed poses. Validate both maps, wall buys, input,
   pause, death/respawn, achievements, bot controls, split-screen and
   offline save/reload. Measure frame pacing with one and two viewports.
4. Only then qualify the two Windows ZIPs from the actual runnable Rust
   shell, preserving source, licensing, and rollback manifests.

### Windows compatibility bridge

The Rust executable owns the visible window and starts the adjacent
offline engine executable. The latter has a hidden callback handle,
draws the original game through its existing CPU renderer, and answers on
its inherited stdin/stdout pipes only. DHF1 is a fixed-size 960 x 564 BGRA
frame with a bounded header. Commands are fixed 16-byte messages. One
frame is outstanding and reuses its staging buffer. A local child
process is not a hosted server. The final presentation texture belongs
to Rust; this does not yet move the existing room drawing or simulation
onto the GPU.

For a functional smoke run, pass the engine path and a new D: fixture
folder to `--smoke-game`. It never reads or modifies personal saves.
The test exercises the profiles menu, real first-person map frames,
engine state after look/fire, and After Action, and captures screenshots
inside the fixture directory.

The smoke tests also simulate two distinct controller slots and a
disconnect in each split-screen mode. This does not replace hands-on
testing of two physical controllers, focus loss and reconnect.

## Android gate

Begin only after the Windows gates pass. Reuse the Rust renderer's scene
consumer and normalized actions with an Android EGL/OpenGL ES surface.
Windows' WinForms-backed drawing and .NET Framework child executable
cannot run on Android: a portable engine/draw backend is still required.
Use the Windows-test captures and input scripts before attempting mobile
release. See the adjacent staging-level `ANDROID_PORT_PLAN.md` for the
original failure analysis and cloud storage release destination.
