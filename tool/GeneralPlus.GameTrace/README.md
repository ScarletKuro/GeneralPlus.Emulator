# Emulation traces and speed

Runs a game headlessly with a fixed input script and prints one line per emulated second: SHA-256 fingerprints of RAM plus the frame buffer and of the cumulative audio stream, the instruction and master-tick counts, and the host time that second took. Board wiring comes from the same device profiles the desktop uses.

Matching fingerprints show that two builds produced the same sampled RAM/video,
cumulative audio and execution counters. Use this before and after a change that
should not alter behaviour, such as a refactor or a performance optimization.

These second-level fingerprints observe RAM, pixels, cumulative PCM and execution
counters; they do not prove equality of every internal hardware field. For stronger
verification, `--script SCENARIO --diagnostics DIR` writes full per-frame observations.
Compare them with `--expect-frames DIR/frames.jsonl.gz` to stop at the first differing
frame and write CPU/memory/video/audio diagnostics. Replay and GameTrace accept the
same scenario and detailed archive formats. See [development tools](../../docs/DEVELOPMENT_TOOLS.md).

`--save SAVE` starts from an existing save, and `--profile ID` selects device wiring.
JSON scenarios can also name their initial save and profile. With `--script`, the
scenario's frame count replaces `--seconds` (the last output second can be partial).
Without a script, the existing periodic button pattern and `.trace` format are preserved.

## One game

From the repository root, with the reference BIOS:

```powershell
dotnet run --project tool/GeneralPlus.GameTrace -c Release -- --rom "D:\Games\game.bin" --boot "D:\Firmware\gpl951.bin" --seconds 20 --output before.trace
```

Omit `--boot` for independent mode. Compare a later build against the recorded trace:

```powershell
dotnet run --project tool/GeneralPlus.GameTrace -c Release -- --rom "D:\Games\game.bin" --boot "D:\Firmware\gpl951.bin" --seconds 20 --expect before.trace
```

`--expect` stops at the first emulated second whose fingerprint differs. `--max-host-ms N` fails when any emulated second takes more than `N` ms of host time; 1000 means real time.

Exit codes: 0 success, 1 invalid arguments or I/O failure, 2 trace mismatch, 3 slower than the budget, 4 the game cannot run in the requested mode (for example an arcade image without an SPI boot header in independent mode).

## Every game in a folder

`scripts/trace-roms.ps1` traces every `*.bin` below a folder in both modes and prints a status table:

```powershell
./scripts/trace-roms.ps1 -RomDirectory D:\Games -Boot D:\Firmware\gpl951.bin -Output artifacts/traces/before
./scripts/trace-roms.ps1 -RomDirectory D:\Games -Boot D:\Firmware\gpl951.bin -Output artifacts/traces/after -Baseline artifacts/traces/before
```

Runs are sequential by default so the speed figures are meaningful. Pass `-ThrottleLimit 8` for faster trace comparisons when speed does not matter. `scripts/verify.ps1 -RomDirectory … -Boot …` adds the same step to the full verification, failing if any emulated second takes longer than real time (`-MaxHostMs`, default 1000).

## Speed against another revision

`scripts/compare-speed.ps1` builds this tool from the working tree and from a git revision, runs both on every game in both modes, alternating and keeping each build's fastest of several rounds, and prints the change per game with whether the traces match:

```powershell
./scripts/compare-speed.ps1 -RomDirectory D:\Games -Boot D:\Firmware\gpl951.bin -Baseline HEAD -Rounds 2
```

It exits 2 when any trace differs, since a performance change must not alter emulation.
