# Death Hand Lite Android 0.1.4-dev28: Windows combat-media comparison

Scope: offline Windows Lite's authored sound files, enemy identities and directional art, and local combat confirmation. This is not a claim that all Windows AI decisions, animation transitions or Android audio hardware sound identical.

| Artifact | Bytes | SHA-256 |
| --- | ---: | --- |
| Signed Android APK | 143889932 | C5B6B1529B4EBE67788ACE3C12857015376DD7DDC7472E44185720BB7B6F295D |
| Matching Android source ZIP | 724450395 | A5C84974899792C122D743793AA5EF31F413C9BCD26ACD586D86B6BEA73CC13E |

Runtime source `412ec69bfcee2894dba3d9b8abf458b0f4ac57d4`, app ID `com.melodiumhouse.deathhandlite`, version code 28. Both ARM64 and x86-64. Development signer SHA-256 `199EB7E35AFE0DFA452FFE3E49D9972B8C10220BDD7AE439440AB88F90C1E623`.

## Checked against Windows

- Compared every audio entry in the signed APK directly to the Windows sound folder. All 280 paths and file hashes match: 270 MP3s and ten WAVs, including eight generated fallback WAVs. Dev27 shipped 21. The bundled library includes room ambience and guard voices; inclusion does not mean every recording is triggered in a short playthrough.
- Compared roster order and individual pixels for 296 directional views. Bunker has 13 enemies, including Red-Eye Stalker. Colditz has 16 guards and eight infected. All eight facings for each actor match the corresponding Windows frame's full alpha channel; RGB differs by at most one level during PNG composition. The build also verifies per-class base images and all 24 Colditz attack images exist.
- Tests exercised both seats on both maps for body hit, kill, headshot and headshot-kill, including zero damage and repeat strikes on dead targets. Distinct white, red, yellow and gold feedback belongs to the shooter. Enemy selection tests reached all 37 entries through the authored wave and rarity rules. All 16 Rust library tests and both authored-map integration tests passed.
- Audio now has variant and layer selection, nearby enemy weapon reports with distance attenuation, zombie growls, guard reactions, hit/kill/head cues, throwables and Colditz room ambience. One shared device mix avoids duplicating each enemy report in split-screen.

Reproduce the pixel/audio comparison from the Lite project root with Python and Pillow: `python Android/tests/verify_windows_media.py Client path/to/DeathHandLite-0.1.4-dev28.apk`. The comparator is included in the supplemental evidence. The signed APK recipe independently checks the Windows audio hashes, roster and required art before writing its manifest.

## Installed and rebuild results

- Extracted the complete matching source ZIP independently and rebuilt ARM64 and x86-64. All 690 ZIP entries in the rebuilt APK matched the first signed APK by name and SHA-256. Both verify with the existing development signer. No claim of identical outer signing-container bytes.
- On two disposable offline x86-64 Android guests, normal install/upgrade from dev27 succeeded. The installed Android framework opened all 280 assets as audio tracks. The actual HUD painter produced the correct four colors, clear center gap, headshot ticks and blank other-seat area. Solo Bunker and Colditz survival and deathmatch loaded. The tests exercised firing, ADS and reload. Split Bunker deathmatch and Colditz competitive zombies loaded with two independent OS virtual gamepads.
- First attempt at an equipment isolation screenshot sampled the loading cover as its before image. The corrected test waits for both HUDs. On the repeat, the original exact-color crop comparison produced 0 changed P1 pixels and 144 changed P2 pixels (requirements <=3 and >=12 respectively). A separate Python/Pillow read verified both images; these were not fabricated frames. The Windows test harness subsequently failed creating a bitmap. The host reported about 0.6 GiB free RAM and about 0.24 GiB free on C:. Not evidence of an Android game crash. Subsequent split combinations, reconnect, and post-game checks were not completed on dev28. No physical gameplay or speaker-listening acceptance.
- First install verified on ARM64. No physical gameplay claim.
- Status: signed **private test build**, not promoted over the previously qualified dev27. The two payloads were staged and read back by SHA-256 in the existing private Windows cloud storage candidate folder; actual cloud sync is unverified. The original Windows/Android editions and user saves remain untouched.
