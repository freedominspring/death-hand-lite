# SMP Block Foley (0.374)

These files belong to this Client install only. The game already plays installed material foley; no API key or audio download is required.

Optional dedicated replacements can be named `smp_ACTION_MATERIAL.wav` or `.mp3`, with ACTION one of `dig`, `break`, `place`, `step`, and MATERIAL one of `soil`, `stone`, `wood`, `metal`, `crystal`. For variety, the existing audio loader accepts suffixes `_01` through `_12`. Restart the client after replacing files so cached paths refresh.

Examples: `smp_dig_stone_01.mp3`, `smp_break_wood_02.mp3`, `smp_place_soil.mp3`.

No new sounds were generated in 0.374. Default mappings:
- Soil: impact_dust variants.
- Stone: bullet_impact_stone; break uses prop_break variants.
- Wood: bullet_impact_wood; break uses prop_break variants.
- Metal: bullet_impact_metal; break uses impact_spark variants.
- Crystal: bullet_impact_glass; break uses glass_break variants.
- Footsteps: boots_wood_single or boots_stone_single; soft soil uses quieter impact_dust.

Generic prop-break recordings are temporary shared foley for stone/wood, not bespoke recordings of every material. Keep optional replacements short, dry, without music or speech, and with no silence at the start. A useful prompt template is: "One short close-miked [metal pick striking stone / shovel digging soil / timber cracking / block settling into place / bootstep] for a first-person voxel survival game. Realistic dry foley, sharp contact with a short natural debris tail, no voices, no music, no ambience, no silence before the action." Aim for 0.15-0.35 seconds for strikes/steps, 0.3-0.8 seconds for breaks.

Tool contact is timed within its swing. Break/place confirmation is server-owned; rejected edits do not play a success burst. Distance attenuates nearby players' sounds to silence at 24 blocks. Global volume and mute apply. Quiet step/dig cues are rate-limited; at most three confirmed block sounds are admitted per update before the existing bounded audio queue.
