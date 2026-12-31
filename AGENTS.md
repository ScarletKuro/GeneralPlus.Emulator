# Managed source organization

- Put each class, struct, record and interface in its own matching file.
- Put partial implementations in `Type.Subsystem.cs`, following `Gpl951xx.Gpio.cs`.
- Keep private nested helper types in an owning partial file such as `SpgSoundProcessor.AudioTimer.cs`; preserve their visibility.
- Keep methods and control flow readable and multiline.
- Do not add wrappers that only forward, abstractions with a single use that nothing needs yet, or comments that repeat the code. Keep comments that give hardware evidence, a constraint or the reason for a decision that is not obvious.
- Do not name specific games in code comments, project files or other tracked source; describe the behaviour or workload instead. Commit messages may name games.
- Prefer maintainable designs over preserving existing structure. Refactor profiles, abstractions, public contracts and subsystem boundaries when that produces clearer code and behavior; breaking changes are acceptable. Update affected callers, tests and documentation together. Do not retain awkward compatibility layers unless the user requires compatibility.
- Saves made by any tagged public release must keep loading: checkpoint and container formats, board hardware identities and card images. Untagged development states need no compatibility; change formats freely between releases and do not carry intermediate shapes forward. Before a change alters what a save records, compare against the latest release tag; when it would stop a released save from resuming, keep reading the released form and pin it with a test using values from that release. A released save may cold-boot only when the board hardware it describes really changed.
- Keep task scope tied to the user's request. New files or ROMs appearing during work do not authorize additional device support; finish the requested work and report back before expanding scope.
- Before removing unused reference-derived members or arguments, check the production C++ implementation. If C++ uses them for behaviour, port the missing call path; if they are unused there too, or used only for logging, remove them and record any hardware feature they describe as a gap in the chip family's reference audit (`docs/gpl951xx/REFERENCE_AUDIT.md`), or in `docs/CPU.md` for the CPU core.

## Designing a change

- Before substantial work, note the starting revision and any uncommitted changes already there, so that the final review can tell them from yours.
- Before a substantial change, find the closest existing feature (another boot medium, peripheral, control or save section) and follow it from its callers to the code that owns it. Read what `docs/ARCHITECTURE.md`, `docs/SAVE_FORMAT.md`, `docs/INPUT_PROFILES.md` and the chip's hardware notes say about it. State briefly where the new design follows it, where it departs and why, then proceed; ask only when the decision is the user's.
- For new state, decide who owns it and what happens to it on reset, resume, cold boot, a rejected checkpoint and a change of board.
- Keep the player's progress in the save's storage section, never only in the checkpoint: a later version may reject the checkpoint, and a cold boot ignores it.
- Check everything that can fail before changing the running machine or replacing a save. A refused restart, restore or import leaves both as they were.
- Model a hardware difference in the chip or the part that has it. A branch on a cartridge format or profile in `DeviceSession` or a host usually means a lower layer breaks its contract; fix it there. Do not tie a behaviour to an unrelated part that happens to be on the same board.
- Use the existing register, pin and peripheral helpers instead of reading registers again: a low output latch, for example, drives a pin only when its direction is output. In the hardware notes, say whether a behaviour was seen in firmware, documented, measured or assumed.
- Do not give two concepts names that are easily confused, such as a singular and a plural. Define a limit once and use it wherever a host or tool produces or accepts the data.
- New controls follow the existing ones in every host: key hints, key and controller mappings, help text and spacing.

## Reviewing a change

- Before finishing a substantial change, read its complete diff from the starting revision, including uncommitted files. Look first for lost progress or state, failure paths, timing and effects on other boards; then for duplicated rules, missed callers and documentation that claims more than was checked.
- Fix confirmed problems in scope. Report the others, also when they were there before or seem unlikely, with what was verified, assumed and skipped.
- When only a review was asked for, change nothing. Try to reproduce each suspected defect in the current code. Say which were reproduced, which follow from reading the code and why they could not be reproduced, and which are only risks or preferences.

## Verification and performance

- Run `scripts/verify.ps1` before committing core changes, with `-RomDirectory` and `-TraceBaseline` for emulation changes. A refactoring or speed change must keep every ROM trace bit-exact.
- A change to modelled hardware may change the trace of a game that uses that hardware; the old trace recorded the old error. For every trace that changes, find the guest instruction where the runs part and what it reads (`tool/GeneralPlus.Debug`), and decide from the firmware and the manuals whether the real chip would affect that game. If so, accept the new trace, check its screens and sound, and report the reason. If not, or if no cause is found, the change is wrong or unfinished. Never add a condition for a game, profile or mode to keep an old trace, and do not ask the user to choose between the trace and the hardware: show the evidence.
- When firmware is the evidence for a register, find every place that reads it (`xref`, also in code copied to RAM) and check that the model satisfies all of them, not only the one that hung.
- Test timing-sensitive hardware through guest instructions, with the interrupt arriving at every cycle around them (`InterruptBoundaryTests` of each chip), not only through host register writes. New machine state, and each new boot medium, must pass the chip's `LifecycleTests`: reset, restore over a running machine, and `Peek` of banked memory. For a peripheral that transfers data, also test a restore in mid-transfer, and DMA with bytes already waiting in its FIFO.
- For stored progress, test resume, cold boot, a checkpoint that cannot be restored, a refused restart, and the largest save against the import limit.
- Confirm that a regression test fails without its fix, with the other fixes of the change still in place. Fixtures for released saves are files the tagged build itself wrote (`tests/GeneralPlus.Core.Tests/Released/`).
- Desktop tests cannot run generated WebAssembly: after changing the translator or compiled execution, also run `scripts/check-compiled.ps1` (`verify.ps1 -CompiledCode`), with `-RomDirectory` for every game; it checks the WebAssembly and IL backends.
- Judge performance changes across all available ROMs (`scripts/compare-speed.ps1 -Baseline <revision>`), and web changes in the browser with an AOT publish (`scripts/run-web.ps1`). Keep only measurable gains.
- WebAssembly speed in mobile browsers is the performance priority. Measure CPU and core changes under WebAssembly AOT and Native AOT as well as the JIT (`scripts/compare-runtimes.ps1`); keep a change that makes WebAssembly faster and leaves the other runtimes no slower. See `docs/DEVELOPMENT_TOOLS.md` for inspecting the generated code.
- Compare performance variants as separate builds (worktrees, as the scripts do), never by switching files in one tree between runs.
- Reproduce game-screen reports with `tool/GeneralPlus.Replay`: a save plus an input script gives screenshots, per-frame cost and watched RAM. A replay proves only what it exercises: one in which the game never writes its storage says nothing about saving, so test that with a synthetic cartridge. Its per-second traces back `scripts/trace-roms.ps1`.
- Use `tool/GeneralPlus.Debug` for guest instruction stepping, disassembly, breakpoints and CPU watchpoints. See `docs/DEVELOPMENT_TOOLS.md` for shared input scenarios, recording and first-frame divergence reports; keep ROMs, saves and generated diagnostic captures outside tracked source.
- Device images for local verification and debugging, when present, are in the git-ignored `roms/` folder, sorted by chip family; read its local README before using them, and never reference its contents from tracked files.

### Long-running checks in OpenAI Codex

- Start each benchmark, AOT publish, trace sweep or verification run once. Let the shell wait for completion. Keep timed comparisons separate from other builds and CPU-heavy checks.
- With Codex tools, use `exec_command` and keep its session ID. While it returns a session ID, await `write_stdin` with empty input and a long wait (120000 ms or more). Put this loop inside one `functions.exec` call when available. If the call yields a cell ID, resume that cell with `functions.wait` using a long wait. A yield is not a failure or a reason to restart.
- Keep full output in a separate log per run under ignored `artifacts/`. Run PowerShell scripts through a child `pwsh -File` so redirection captures `Out-Host` tables too. Save the exit code before filtering output and propagate it to the caller.
- Return only totals, state or trace mismatches, and the log path on success. On failure, read the first relevant error and a short excerpt. Avoid repeated log tails, process listings and unchanged progress updates. Investigate if the run exceeds its expected duration or needs input.

Run this example in a dedicated shell at the repository root after setting `$baseline` and `$romDirectory`.

```powershell
New-Item -ItemType Directory -Force artifacts | Out-Null
$log = "artifacts/runtimes-$(Get-Date -Format yyyyMMdd-HHmmss).log"
pwsh -NoProfile -File ./scripts/compare-runtimes.ps1 -Baseline $baseline -RomDirectory $romDirectory *> $log
$code = $LASTEXITCODE
Write-Output $log
Select-String -Path $log -Pattern 'Total|DIFFERENT|Fastest of'
if ($code -ne 0) { Get-Content -LiteralPath $log -Tail 12 }
exit $code
```

## Web frontend

- The interface is shared (`GeneralPlus.Interface`: `EmulatorApp`, `interface.js`) and talks to the emulator only through `EmulatorClient`, `IEmulatorHost` and `IEmulatorEvents` in `GeneralPlus.Hosting`, which also holds the in-process host (`LocalEmulatorHost`); keep host specifics out of it. In the browser, emulation runs in a Web Worker with its own .NET runtime (`WorkerEmulator`, `wwwroot/js/worker.js`), connected by `WebEmulatorHost` and `page.js`. Keep machine access out of page code.
- Before committing a change that affects the touch interface (controls, profiles that add controls, layout, styles), check it on a phone-sized viewport in all four states the browser and Android reach: portrait and landscape, each with and without fullscreen (Android always uses the fullscreen layout). Every control must be on screen, reachable and arranged like the profile's other boards, and panels the change opens must fit too. Use the real interface through `scripts/check-touch-layout.ps1` (see `docs/DEVELOPMENT_TOOLS.md`) and look at its screenshots, not tests alone. `scripts/audit-interface.ps1` shows every profile in every layout without a ROM: run it before and after a layout or style change and look at what it marks as changed or not fitting.

## Repository layout

- `global.json` may select Microsoft.Testing.Platform as the test runner. Do not add SDK-version pins or SDK-selection settings unless explicitly requested by the user.
- Production projects belong under `src/`; test projects belong under `tests/`.
- Code generation for guest code belongs in `GeneralPlus.Compilation.*` projects, which reference Core; Core never references them. They reach Core only through its public compiler contract (`src/GeneralPlus.Core/Cpu/Compilation/`). Do not add `InternalsVisibleTo` from Core to production projects; extend the contract deliberately when a compiler needs more.
- Standalone command-line utilities belong under `tool/`.
- Build and repository-maintenance scripts belong under `scripts/`; implementation documentation belongs under `docs/`.
- Update `docs/ARCHITECTURE.md` when adding, removing or renaming a project, or when moving a boundary between subsystems; keep lists, measurements and status in the topic documents.
- Declare needed build settings directly in each `.csproj`; omit redundant SDK defaults. Do not add `Directory.Build.props` or `Directory.Build.targets`.
- Group `.csproj` settings in labelled groups as the existing projects do (`Build`, `Documentation`, `Native AOT`, `Project references`, `Content files`). Libraries and tools that read or write JSON set `IsAotCompatible` with `VerifyReferenceAotCompatibility` (which also implies `IsTrimmable`).
- Serialize JSON only through source-generated `JsonSerializerContext` metadata and named record types: no anonymous objects and no reflection-based `JsonSerializer` overloads. With `IsAotCompatible`, the trim and AOT analyzers turn such calls into build errors under `--warnaserror`.
- Use normal project `bin/` and `obj/` outputs; verification scripts may select `artifacts/` explicitly.
