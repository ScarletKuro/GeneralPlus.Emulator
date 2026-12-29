# Managed source organization

- Put each class, struct, record and interface in its own matching file.
- Put partial implementations in `Type.Subsystem.cs`, following `Gpl951xx.Gpio.cs`.
- Keep private nested helper types in an owning partial file such as `SpgSoundProcessor.AudioTimer.cs`; preserve their visibility.
- Keep methods and control flow readable and multiline.
- Do not name specific games in code comments, project files or other tracked source; describe the behaviour or workload instead. Commit messages may name games.
- Prefer maintainable designs over preserving existing structure. Refactor profiles, abstractions, public contracts and subsystem boundaries when that produces clearer code and behavior; breaking changes are acceptable. Update affected callers, tests and documentation together. Do not retain awkward compatibility layers unless the user requires compatibility.
- Saves made by any tagged public release must keep loading: checkpoint and container formats, board hardware identities and card images. Untagged development states need no compatibility; change formats freely between releases and do not carry intermediate shapes forward. Before a change alters what a save records, compare against the latest release tag; when it would stop a released save from resuming, keep reading the released form and pin it with a test using values from that release. A released save may cold-boot only when the board hardware it describes really changed.
- Keep task scope tied to the user's request. New files or ROMs appearing during work do not authorize additional device support; finish the requested work and report back before expanding scope.
- Before removing unused reference-derived members or arguments, check the production C++ implementation. If C++ uses them for behaviour, port the missing call path; if they are unused there too, or used only for logging, remove them and record any hardware feature they describe as a gap in the chip family's reference audit (`docs/gpl951xx/REFERENCE_AUDIT.md`), or in `docs/CPU.md` for the CPU core.

## Before substantial changes

- Record the starting revision and identify existing working-tree changes. Read the relevant parts of `docs/ARCHITECTURE.md`, `docs/SAVE_FORMAT.md`, `docs/INPUT_PROFILES.md` and the chip's hardware notes.
- Trace the closest existing implementation from its callers through the subsystem that owns the behaviour. For new state, identify who owns it, how long it lives and what must survive reset, restore, failure and a change of board.
- Briefly describe the design, any important departure from precedent and how you will test it. Proceed without waiting for approval unless a decision needs the user.

## Engineering principles

- Keep hardware differences in the subsystem that models them. Before adding a device-specific branch to shared session or host code, check whether a lower layer can meet the existing contract.
- Keep persistent progress recoverable independently of an optional checkpoint. A cold boot must be able to use saved storage without restoring CPU or RAM state. Validate a replacement or restart before changing the live machine or overwriting its save.
- Reuse existing register, GPIO and peripheral helpers. For example, a low output latch alone does not establish that a pin is driven low. Record the evidence for hardware behaviour and distinguish firmware observations, hardware measurements and assumptions.
- Give distinct concepts distinct names. Reuse input mappings, control styles and keyboard-hint conventions across hosts. Define shared limits once and check every producer and consumer, including desktop, browser, Android and tools.
- Keep each subsystem's responsibilities together. Remove redundant wrappers, speculative abstractions and comments that repeat the code. Keep comments that explain hardware evidence or a non-obvious constraint.

## Regression coverage

- Test observable behaviour at the boundary where it matters. Cover relevant transitions, failure paths and limits. When several fixes interact, check that each regression test detects its own fault with the other fixes still present.
- For persistence changes, exercise resume, explicit cold boot and valid storage without a usable checkpoint. After a rejected operation, compare the live state and verify what survives a subsequent save and reload. Check that the largest supported export fits the import paths.
- For peripherals, consider reset and restore mid-transfer, queued FIFO bytes, DMA, GPIO direction and debugger observation. Extend existing lifecycle tests where the behaviour is shared.
- Check what a replay actually exercises. A run that never changes storage cannot establish that progress survives a restart. Use a focused synthetic test for paths the replay misses.

## Final review

- Before finishing a substantial change, review the complete diff from the starting revision, including pending files. For an independent review, use the requested range and verify the implementation directly before relying on earlier conclusions.
- Look first for lost state, timing errors and regressions on existing boards. Then check ownership, duplicated rules, unnecessary complexity, missed callers, weak tests and unsupported documentation claims.
- For implementation tasks, fix confirmed issues in scope and rerun affected checks. For review-only tasks, give reproductions and distinguish confirmed defects from risks and style preferences. Report what was verified, what remains inferred and any checks skipped.

## Verification and performance

- Run `scripts/verify.ps1` before committing core changes; emulation changes must keep ROM traces bit-exact (`-RomDirectory`, `-TraceBaseline`).
- Test timing-sensitive hardware through guest instructions, with the interrupt arriving at every cycle around them (`InterruptBoundaryTests` of each chip), not only through host register writes. New machine state must pass the chip's `LifecycleTests`: reset, restore over a running machine, and `Peek` of banked memory.
- Confirm that a regression test fails without its fix. Fixtures for released saves are files the tagged build itself wrote (`tests/GeneralPlus.Core.Tests/Released/`).
- Desktop tests cannot run generated WebAssembly: after changing the translator or compiled execution, also run `scripts/check-compiled.ps1` (`verify.ps1 -CompiledCode`), with `-RomDirectory` for every game; it checks the WebAssembly and IL backends.
- Judge performance changes across all available ROMs (`scripts/compare-speed.ps1 -Baseline <revision>`), and web changes in the browser with an AOT publish (`scripts/run-web.ps1`). Keep only measurable gains.
- WebAssembly speed in mobile browsers is the performance priority. Measure CPU and core changes under WebAssembly AOT and Native AOT as well as the JIT (`scripts/compare-runtimes.ps1`); keep a change that makes WebAssembly faster and leaves the other runtimes no slower. See `docs/DEVELOPMENT_TOOLS.md` for inspecting the generated code.
- Compare performance variants as separate builds (worktrees, as the scripts do), never by switching files in one tree between runs.
- Reproduce game-screen reports with `tool/GeneralPlus.Replay`: a save plus an input script gives screenshots, per-frame cost and watched RAM. Its per-second traces back `scripts/trace-roms.ps1`.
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
