# Replays, traces and speed

Plays a game headlessly, from boot or from a save, with an input script or with
the built-in attract input, and records what happened: per-second fingerprints of
the machine, the host time and instruction count of every frame, screenshots and
chosen RAM words. Board wiring comes from the same device profiles the frontends use.

Use it to reproduce a report ("after this, the character does that"), to look at a
game screen without playing by hand, to see what particular frames cost, and to
show that a change leaves emulation bit-exact.

```powershell
dotnet run --project tool/GeneralPlus.Replay -c Release -- --rom "D:\Games\game.bin" --save "D:\Saves\game.sav" --script play.txt --output artifacts/replay --watch 1726,1727 --repeat 3
```

- `--save` resumes a save container: one written by the desktop, or exported from
  the web frontend with **Export save**. The save is only read. Without it the game boots.
  A NAND board's save holds storage only, so it always boots; files beside the image
  are not used. `--diagnostics`, `--expect`, `--repeat`, `--step-check`,
  `--export-save` and the hash and clock assertions need a GPL951xx device.
- `--boot` uses the reference BIOS; omit it for independent mode.
- `--profile` selects a board profile by id when automatic detection does not
  match; `--profiles DIR` selects a custom profile directory. A scenario that
  names a profile plays only on a ROM that profile lists (or with that
  `--profile`), so it cannot drive another device's game.
- `--script` takes a text script (below) or the [shared JSON scenario format](../../docs/DEVELOPMENT_TOOLS.md),
  including desktop recordings, motion/microphone/rotary/sword/selector inputs and
  assertions. JSON scenarios can name their initial save and profile.
  `--scenario NAME` selects a bundled scenario.
- Without a script, the attract input presses the profile's second button every
  three seconds and its first every 1.5 seconds, for `--seconds N` (default 20).
- `--watch` takes hexadecimal RAM word addresses, recorded after every frame.
  Searching for a value that changes with an input (a position that grows while
  Right is held, for example) finds where a game keeps it.
- `--repeat N` runs `N` times, compares complete machine/flash/video/audio
  fingerprints after every frame and reports each frame's fastest time. A mismatch
  fails immediately.
- `--diagnostics` writes complete frame observations to `frames.jsonl.gz`;
  `--expect BASELINE_DIRECTORY` compares every frame with them and writes a
  first-frame divergence report.
- `--export-save NEW_PATH` exports the session at the end for continuation.
- `--audio NEW_PATH.wav` writes the run's audio as a 48 kHz 16-bit stereo WAV, as the
  frontends receive it (left: DAC A plus the sound processor, right: DAC B plus the
  sound processor), to listen to or analyse a sound report. With `--repeat`, the last run
  is written. An existing file is refused.
- `--step-check` runs a second machine beside the replay one instruction at a
  time and compares machine time, the frame's audio and the complete checkpoint
  after every frame. Loop fast-forward and block execution must leave exactly the
  state of executing every instruction; a difference fails with the first frame
  where they part (exit 2). Stepping is many times slower, so keep runs short; with
  `--repeat` only the first run is checked.

`--diagnostics`, `--expect` and `--repeat` need `--output`.

## Scripts

One step per line: a frame count, then the inputs held for those frames. The
machine runs 30 frames per emulated second.

```text
# Unpause, dig left, then pump twice.
4 B
20 -
40 left
3 A
5 -
3 A
```

`-` holds nothing; inputs combine with commas (`10 up,A`). Directions are `left`,
`right`, `up` and `down`; buttons use the profile's ids (case-sensitive, usually
`A` to `D`). An unknown name fails with the board's list of inputs.

## Output

The console shows the frame-time median, 95th percentile and maximum, the average
instructions per frame with the share loop fast-forward accounted and the managed
bytes allocated per frame, the iterations and instructions loop fast-forward recorded
with a fingerprint of the evidence they gave its analysis (equal fingerprints mean two
ways of recording gave the same evidence), the slowest frames with their step, the
watched words at the end of each step, and, as its last line, the average and worst
host time per emulated second.

With `--output DIR`:

- `step-NNN-frame-NNNNN.png` after each step (the attract input has one step);
- `frames.csv`: frame, step, inputs, host milliseconds, instructions (fast-forwarded ones
  included), `skipped` (of those, the instructions loop fast-forward accounted instead
  of executing), `allocated` (managed bytes the emulator allocated during the frame)
  and one column per watched word;
- `trace.txt`: the per-second trace (below);
- `frames.jsonl`, `metadata.json`, `run.json` and `report.json`, and with
  `--diagnostics` or `--repeat`, `frames.jsonl.gz`.

## Traces

A trace has one line per emulated second: SHA-256 fingerprints of RAM plus the
frame buffer and of the cumulative audio stream, the instruction and master-tick
counts, and the host time that second took. `--trace FILE` writes it without an
output directory. Matching fingerprints show that two builds produced the same
sampled RAM/video, cumulative audio and execution counters; for every internal
hardware field, compare frame archives with `--diagnostics` and `--expect`.

```powershell
dotnet run --project tool/GeneralPlus.Replay -c Release -- --rom "D:\Games\game.bin" --boot "D:\Firmware\gpl951.bin" --trace before.trace
dotnet run --project tool/GeneralPlus.Replay -c Release -- --rom "D:\Games\game.bin" --boot "D:\Firmware\gpl951.bin" --expect-trace before.trace
```

`--expect-trace` fails at the first emulated second whose fingerprint differs; host
times may differ. `--max-host-ms N` fails when any emulated second after the first two takes more
than `N` ms of host time; 1000 means real time. The first two seconds are left out
because the host is still compiling and tiering up the emulator then; they are
still reported and traced.

`scripts/trace-roms.ps1` traces every `*.bin` below a folder in both modes and prints a status table:

```powershell
./scripts/trace-roms.ps1 -RomDirectory D:\Games -Boot D:\Firmware\gpl951.bin -Output artifacts/traces/before
./scripts/trace-roms.ps1 -RomDirectory D:\Games -Boot D:\Firmware\gpl951.bin -Output artifacts/traces/after -Baseline artifacts/traces/before
```

Runs are sequential by default so the speed figures are meaningful. Pass
`-ThrottleLimit 8` for faster trace comparisons when speed does not matter.
`scripts/verify.ps1 -RomDirectory … -Boot …` adds the same step to the full
verification, failing if any emulated second after the first two takes longer than real time
(`-MaxHostMs`, default 1000).

`scripts/compare-speed.ps1` builds this tool from the working tree and from a git
revision, runs both on every game in both modes, alternating and keeping each
build's fastest of several rounds, and prints the change per game with whether the
traces match. It exits 2 when any trace differs, since a performance change must
not alter emulation.

```powershell
./scripts/compare-speed.ps1 -RomDirectory D:\Games -Boot D:\Firmware\gpl951.bin -Baseline HEAD -Rounds 2
```

## Exit codes

0 success; 1 invalid arguments, input or I/O failure; 2 assertion, baseline,
determinism or trace mismatch; 3 slower than `--max-host-ms`; 4 the game cannot run
in the requested mode (for example an image without an SPI boot header in
independent mode, or hardware the emulator does not implement). Watches accept plain RAM for the selected chip (below word address `0x7000` on GPL951xx). Supplied
initial saves must exist; rejected checkpoints fail instead of silently cold booting.
