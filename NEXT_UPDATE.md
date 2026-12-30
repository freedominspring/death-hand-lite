# Windows Lite 0.1.26+20261215T061046Z / Android Lite 0.1.26-dev66+20261215T061046Z

Items 1 and 2 implemented in this pair. See PATCH_NOTES.md, the Windows
--lite-search-selftest, --lite-arena-selftest, --lite-horde-start-selftest,
--lite-crew-trial, Rust arena/search tests and Android EffectsCheck.
Simulated rounds sample decisions, not all combinations of players, maps
and hardware. Keep longer mixed-team playtests and hardware checks open.

# Next paired update | requested 2026-12-13 14:28:36 UTC

Queued for Windows and Android Lite after 0.1.22+20261213T142836Z / 0.1.22-dev61+20261213T142836Z.
Not shipped by this bug-fix release.

1. Search and Destroy: visible carried, dropped and planted bomb. One carrier;
   drop on elimination; pickup by eligible attackers; readable world and map
   indicators, prompt and pickup on both seats and all input paths. Reset on
   round end. Exercise contested pickup, carrier death and a dropped bomb
   near cover; no inaccessible drops or duplicate ownership.
2. Search bots: use concealment, hold angles, regroup, retrieve, escort, plant,
   guard and defuse. Choose routes by evidence, team numbers and time, without
   hidden opponent locations. Check every map and both sides; measure plants,
   disarms, survival, round duration and stalls, including lone survivor.
3. Zombies crew and multiplayer helicopter addressed in paired 0.1.24+20261214T022946Z
   / 0.1.24-dev63+20261214T022946Z. See PATCH_NOTES.md. Items 1 and 2 remain queued.
4. Preserve solo and split parity, old careers and controller/touch/keyboard
   operation. Record the new UTC versions and rebuild both delivery sets.
