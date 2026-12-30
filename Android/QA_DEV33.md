# Android Lite 0.1.4-dev33: Colditz healing

On dev32, all four 627-by-627 first-person heal textures were entirely opaque. The Android exporter split the source sheet without applying either the Windows asset loader's chroma key or the GPU overlay's frame-edge cleanup. The green appeared behind the amulet, not in the map lighting or in the healing simulation.

Dev33 applies the Windows chroma key to the sheet and cleans each individual frame before encoding its alpha into the APK. This retains the hands, the genuinely green amulet, original alignment, all four distinct stages, health recovery and magicka drain. The filtering runs only at build time. The Windows runtime was not rebuilt or installed.

| Frame | Previously opaque chroma-green pixels | Now fully transparent pixels | Preserved foreground pixels |
|---|---:|---:|---:|
| 1 | 288,534 | 291,133 | 101,996 |
| 2 | 268,134 | 271,861 | 121,268 |
| 3 | 267,913 | 268,844 | 124,285 |
| 4 | 269,110 | 269,346 | 123,783 |

The only changed files under APK `assets/` are these four PNGs. Every retained foreground pixel has the same RGB as before; both ARM64 and x86-64 runtime libraries are byte-identical to dev32.

**Installed gameplay check.** Offline API 31 x86-64 emulator, real Colditz map, first-person GLES renderer and normal damage and heal input. Paired framebuffer reads froze each stage and disabled only that texture for comparison. A solo operator recovered 38 HP within the sampled interval, spent magicka and displayed all four frames. The split operator also healed 38 HP. Each stage affected at least 11,111 pixels in solo and 2,774 in split, with zero changed pixels in the unaffected viewport. The small remaining bright green region is part of the jewel; saved captures show the courtyard floor, wall and sky outside the hands. This comparison exercised P1 in split screen, not a second independent P2 cast. Reproduce with `Android/Test-Emulator.ps1 -HealingOnly` plus the matching instrumentation and normal SDK/JDK/APK/staging arguments.

**Physical install.** Same-signer update from dev32 verified. No physical gameplay claim.

**Controller baseline.** The exact prior delivered dev32 also completed the full two-virtual-controller route: all three split modes on each map, independent views and HUD controls, reverse-order reconnect with the original seat assignments, and controller results navigation (awards fixture). This was an emulator test on dev32, not two people using physical pads on dev33.

Runtime source: `e03598d6959414705a4b63fcb943fc33c0094873`. Signed private APK: 148,559,196 bytes, SHA-256 `EEBB38A57ED4CC0CB9C9900C2D9FB6EBE5535209D0052E8D5271A034391E6B8C`. Matching source ZIP SHA-256: `47B05053BB51AC887A7C5EB319A0C486CCA18A94EC8F6E1A64DBDDDAEAF92FD3`. The separate rebuild receipt compares Git blobs with ZIP contents and both APKs entry by entry.

**Windows task queued, not fixed here:** severe framerate drop immediately on loading Colditz. Record frame times for solo and split screen at spawn, in the courtyard and indoors, compare Bunker under matching settings, then isolate the expensive pass before changing rendering quality. Android healing results do not diagnose that issue.
