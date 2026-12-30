# Android Lite dev26: controls and movement

Private Android 0.1.4-dev26, app ID `com.melodiumhouse.deathhandlite`. Windows reference: offline Lite 0.1.3, ec7017b. No original installation or Windows executable was changed.

## Behavior and evidence

- Controls > Keyboard bindings lists 32 solo actions per operator. The editor opens at the existing key and swaps conflicts. On the installed Android APK a virtual controller opened the editor, changed Move forward from W to X, restored W, and returned to Settings. See `QA/keyboard-choice.xml`, `keyboard-changed.xml` and `keyboard-restored.xml` inside the visual QA ZIP. Separate Android instrumentation checked persistence, profile isolation, reserved Back and restoring defaults.
- Left-stick click can slide while moving forward, using Windows slide eligibility, stamina and duration. Crouch/prone and the six direct keyboard weapon slots are no longer collapsed into one toggle or cycle. Rust tests exercised both maps, the two seats independently, refusal of an unowned slot and a stationary slide. Keyboard gameplay is solo-only.
- Farm: the guest bought and listed a miner for 1 GOLD. The controller first cancelled a withdrawal; inventory still said "Listed: 1 GOLD". It then confirmed a new withdrawal; the same miner ID again showed its mining power and was no longer marked as listed. This is a completed controller UI transaction, not just a successful storage-method call. The supplemental controller runner is from QA commit 4ded8a1; it changes no APK code.
- The clean package reproduced all **431 APK entries**, including both native ABIs and all 425 runtime inputs. Fourteen unit tests, two arena/presentation tests and the 200-camera Windows geometry regression passed. These compare authored tiles, collisions, ray hits and planes, not overall pixel equality.
- In the installed guest all four solo and six two-seat combinations loaded. Two distinct virtual inputs changed their own seats, paused and reconnected in reverse order. Records, Farm, loadout, results and the compact controls screens were operated by controller. The open profile name retained its first character on disconnect and accepted a second after reconnect. The result-menu instrumentation passed; this does not mean ten entire matches were played to completion.
- The separate GLES test collected twelve images with one effect toggled at a time. Changed pixels in Bunker / Colditz: corpse 146 / 20, explosion 321 / 94, impact 380 / 6. These prove those effects were visible at those fixtures, not that lighting is identical to PC.

## Short emulator timing samples

Each scene sampled 126 presentation intervals; median / p95 / worst, in milliseconds:

| Scene | Median | p95 | Worst |
| --- | ---: | ---: | ---: |
| Bunker solo | 16.50 | 19.68 | 264.87 |
| Colditz solo | 16.83 | 19.88 | 34.45 |
| Bunker split | 17.65 | 34.97 | 53.08 |
| Colditz split | 29.67 | 35.42 | 51.81 |

The bunker outlier is real in this sample. These are short SwiftShader emulator windows with concurrent host work, not a controlled change in phone FPS. No Galaxy S22, Bluetooth or thermal check was performed.

## Matching files

Source revision `ba6e649e7ac90600c91ed940d30b6716182f9c0c`. Development certificate SHA-256 `199EB7E35AFE0DFA452FFE3E49D9972B8C10220BDD7AE439440AB88F90C1E623`. Private key and players' saves excluded.

| Artifact | Bytes | SHA-256 |
| --- | ---: | --- |
| Installed APK | 134367328 | E8F6B664FA8B869E19C975426DC031AC879CE84AC7C36A4CC4B63049FFB22F54 |
| Independently rebuilt source ZIP (1,796 inputs) | 724425159 | 0A8504AEF4078E915A189C4715BB1AF7A7B866109C02940B99550C1B81F9D0B8 |

The independent signed wrapper hash is C07E4B1EE52959B98F1CA673467F0A90769273B28947D998954796A8CAD29923. Archive-entry identity, not bit-for-bit signed-container reproducibility, was verified. Remaining in dev26: Windows-style standings detail, page/row keyboard navigation, vaulting, leaning, and precise presentation differences. Local cloud storage verification does not certify cloud synchronization.
