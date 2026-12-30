# Windows Lite 0.1.5: Colditz performance

The Rust window already used OpenGL to display the frame. The engine producing it was forced onto GDI. The Colditz courtyard had to redraw hundreds of projected textured faces whenever players turned past the software cache threshold. In the recorded runaway solo frames its castle pass alone took 544-618 ms. That was a rendering problem, not a zombie simulation bottleneck.

The hosted engine now records the same gameplay draw calls used by the existing OpenGL world renderer and composes them into its offscreen framebuffer. It reads the result back once for the existing Rust window transport. That transport and readback are still costs, but the engine no longer rasterizes every castle face on the CPU. No castle faces, map data, texture files, or default quality settings were changed. If OpenGL composition fails, it draws the current frame on the CPU and stays on the safe fallback for the session.

Startup profiling also showed the sprite pass decoding three large fallback atlases even before returning a visible enemy. The hosted engine keeps normal directional sprites and loads the fallback atlases only when the first visible fallback enemy needs one. First-frame setup still costs more than a steady frame.

## Measurements

On the same Windows PC at native 960x540 gameplay resolution, the baseline hosted engine with turned viewpoints recorded Colditz p95 of 554 ms solo and 533 ms split. The new build under the stronger alternating-turn benchmark gave:

| Scenario | Median | p95 | Worst steady frame |
| --- | ---: | ---: | ---: |
| Colditz spawn/courtyard, solo | 12.14 ms | 18.67 ms | 20.78 ms |
| Colditz courtyard, split | 19.20 ms | 31.64 ms | 35.90 ms |
| Colditz interior deathmatch, solo | 12.25 ms | 17.30 ms | 182.30 ms |
| Colditz interior deathmatch, split | 16.07 ms | 23.17 ms | 40.01 ms |
| Bunker, solo | 11.76 ms | 17.67 ms | 19.60 ms |
| Bunker, split | 17.36 ms | 28.05 ms | 31.60 ms |

These are frame-request durations (tick, GPU composition, readback, and process pipe), not a guarantee of monitor FPS. The cold initial frame was 1.97 s solo and 1.04 s split in the new run. First-use art can still cause an isolated hitch (for example the solo interior). A forced GPU failure produced a nonblank, playable CPU frame and clean exit; as expected, the CPU fallback does not get the accelerated frame times.

Reproduce using `python -B Installer/test_hosted_render.py <engine> <new-disposable-folder>`. The map/mode, split state, GPU use, frame colors, After Action and clean exit are checked. The frame flow uses simulated controls, not physical two-controller acceptance.

## Package and desktop verification

Runtime revision: `f2c5b02436e40baf836f02c1f26375be521d99de`. The exact desktop shortcut binaries and the isolated installed copy both completed the Rust OpenGL smoke test on an RTX 4060 Laptop GPU. The 16-enemy Colditz stress test produced steady p95 values of 16.17 ms solo and 25.26 ms split (240 frames per seat configuration, test renderer submission). Castle projection equivalence and cache isolation tests passed. Two physical controllers were not exercised.

The installer passed source-on/source-off, separate copy, repair, uninstall with save retention, installed gameplay and three clean exit routes. The installed source rebuilt with a new offline Cargo cache. This package reuses the verified Android dev33 companion; it does not change Android.

| Private Windows package | Bytes | SHA-256 |
| --- | ---: | --- |
| DeathHandLite-Latest-Setup.zip | 1,683,219,351 | `8B6D99DBC2EBA8729D28FF256B11B47542D40770593F6A1B31AE4ADCA4E8B7C4` |
| DeathHandLite-Latest-Itch.zip | 1,573,070,569 | `17C8E8159DEC9294790319F0AE79E520E4C3D795A2ED9639CF2BC7B73012C007` |

Evidence: Windows test install `D:/lite-setup-check-15d4c70d`; pre/post timing and screenshots under `D:/LiteQA/Temp/colditz-windows-baseline-b` and `colditz-windows-gpu-final`. Not a public upload or a claim of cloud synchronization.
