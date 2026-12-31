## Change and regression risk

What can a player do now? What failed before, and how can a reviewer reproduce it?

## Evidence

Use the [developer handoff](https://github.com/freedominspring/death-hand-lite/blob/main/DEVELOPER_HANDOFF.md) to pick the relevant checks. Mark unrelated rows N/A. Name the build or commit tested.

| Check | Result, command or steps, and evidence |
| --- | --- |
| Regression case (before / after) | |
| Shared Rust logic and exported data | |
| Windows (debug / packaged, input, seat count) | |
| Android (host / emulator / device, ABI, input, seat count) | |
| Existing saves, other seat and rollback | |

- [ ] Added or named a regression test, or documented a repeatable manual check.
- [ ] Explained intentional platform differences and listed skipped or blocked checks.
- [ ] Inspected staged files and evidence for private data, keys, real saves and generated outputs.

For rendering changes, show the same scene before and after. For input or save changes, include the failure path (release, disconnect, interruption or cancel). Use disposable profiles and redact identifying details.
