# Death Hand Lite | Last release before engine unification

**Ask for: "Roll Death Hand Lite back to death-hand-lite-pre-rust-0.1.32."**

This is a local, annotated Git tag in D:/LiteQA/Lite. "Pre-Rust"
means before the unified Rust match/renderer conversion. The released Windows
launcher and parts of the Android client already used Rust.

- Windows: 0.1.32+20261217T220923Z (lite-windows-0.1.32)
- Android: 0.1.32-dev72+20261217T220923Z (lite-android-0.1.32-dev72)
- Commit: efd6a7e37683498afb9a42edaf76c3c7206a3916
- Tree: e226e15cb2f18e7fb364a4194d35b55234fee6d4
- Development only: codex/lite-unified-rust. No replacement of the main branch,
  current shortcut, installed executable, APK or saves for this checkpoint.

## Restore the source

Check the working tree and do not overwrite unrelated work. Commit pending edits
on their current branch first. Resolve the tag to the exact commit above, then
create a fresh recovery branch from it; use an unused name for subsequent restores.

```powershell
git status --short
git rev-parse 'death-hand-lite-pre-rust-0.1.32^{commit}'
git switch -c codex/restore-lite-0.1.32 death-hand-lite-pre-rust-0.1.32
```

Do not reset, rewrite or remove the conversion branch or tag. Git protects the
source history, not private data or the physical disk. Do not apply this restore
to Death Hand Local, Native, Revamped or any other game.

## Matching release evidence

Local files read and SHA-256 checked on 2026-12-20. Relative to
D:/LiteQA/Temp/flight72/. These are existing artifacts, not
duplicate backups. Recheck hashes before use. This is not a cloud receipt.

| File | SHA-256 |
| --- | --- |
| windows/candidate-0.1.32-f0b21157/DeathHandLite-Latest-Setup.zip | 0B01E63AF1F4EE831C4BFC3CA0B7059BF1482DD6E105BD9391E1EEABC1355E6C |
| windows/candidate-0.1.32-f0b21157/DeathHandLite-Latest-Itch.zip | 9E26B9924B465DB4ADE5B66CECD6266EEEAB8D8C8C77F76E76F0932C5EE5F71A |
| companion/DeathHandLite-Android-Candidate.apk | 4CF93BC189589E6E887C04B11D216065825B756616238DD041B757032C94E676 |
| companion/DeathHandLite-Android-Source.zip | 2D9DFC7F337020214122DFB0DC0AEC879CF8E7D0B2822C3E4898D17EC79C98CA |

## Save safety is separate

- Before a version change, use Profiles > Export All Profiles. Keep the private
  .dhlsave file outside Git, the installation, build staging and delivery folders.
  Never roll back current careers just because the code was rolled back.
- Preserve same-platform transfers. Windows and Android have different formats.
  See [SAVE_TRANSFER.md](SAVE_TRANSFER.md) for selective import and full restore.
  Full restore replaces the target careers and farm. A code rollback does not
  require doing that. Preserve both old and current exports if schemas diverge.
- Test compatibility with disposable data in isolation first. Keep Windows save
  paths, profile and economy readers, Android package identity and signer,
  database, preferences, PINs, timestamps and backups. Never silently initialize
  an empty career when the saved data cannot be read.
- Do not downgrade the APK, clear app data or uninstall. If a newer build is
  installed, reissue the known-good behavior as a version-forward update only
  after verifying it can read that build's saves. Follow normal release gates.
  On Windows keep a separate test install until compatibility is verified.
- This prototype intentionally has no career writer. Current installations still
  use their existing save readers. Actual old-save -> converted game -> old-reader
  interoperability remains a release gate, not a claim about the prototype.
