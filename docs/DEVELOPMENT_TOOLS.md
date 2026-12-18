# Reproducing and investigating emulator behavior

The [guest debugger](../tool/GeneralPlus.Debug/README.md) and
[Replay](../tool/GeneralPlus.Replay/README.md), which also records the per-second
traces of whole-ROM verification, share the diagnostics library under
`src/GeneralPlus.Diagnostics`. Desktop and headless replays use
`GeneralPlus.Devices.DeviceInputs` for timed board inputs.

## Record a reproduction

Use the desktop's **File → Record replay…** and **Stop recording**, or start recording
at startup:

```powershell
dotnet run --project src/GeneralPlus.Desktop -c Release -- --rom D:\Games\game.bin --record artifacts/reproduction.json
```

Recording creates an initial `reproduction.json.sav` and, on stopping or closing,
a versioned JSON scenario. It records resolved device actions at frame boundaries,
including mouse inputs and device-specific controls. Pause time is excluded.
ROM, boot-mode and device-profile changes or cold boot stop the recording.

Recording begins with neutral host input models: held inputs and motion gestures
are released, the sword is withdrawn and the accessory selector returns to its first
choice. The resulting machine state is captured before execution continues. This
makes host-side sensor timelines reproducible without changing the save format.
The recording includes final machine, video, audio and flash assertions.

Replay it headlessly; its initial save and profile are selected automatically:

```powershell
dotnet run --project tool/GeneralPlus.Replay -c Release -- --rom D:\Games\game.bin --script artifacts/reproduction.json --output artifacts/replayed --repeat 2
```

Recorded reference-BIOS sessions also need the same `--boot BIOS`. The original ROM,
BIOS, initial save and device profile are verified by hash. Keep the scenario and its
initial save together. A recording containing no completed frames does not produce
a scenario. Existing recording filenames are refused.

The desktop also accepts `--input artifacts/reproduction.json`; it selects the
scenario's initial save and profile, runs its frame count by default, and keeps that
save read only. It keeps the initial clock by default, without a time-away dialog.
Select the corresponding BIOS mode when replaying a reference session.
JSON playback is input playback; use the headless tool to evaluate scenario assertions.

## Shared scenario format

```json
{
  "version": 1,
  "name": "finger-up",
  "profile": "punirunes",
  "frames": 120,
  "events": [
    { "frame": 30, "action": "finger.contact", "value": 1 },
    { "frame": 30, "action": "direction.up", "value": 1 },
    { "frame": 60, "action": "release", "value": 1 }
  ],
  "screenshots": [30, 60, 120],
  "assertions": [
    { "frame": 120, "kind": "nonblack", "operator": "ge", "expected": "1" }
  ]
}
```

Events are ordered by zero-based frame number and apply **before** that frame.
Same-frame actions retain file order. Assertions and screenshots use completed-frame
counts: `frame: 1` observes the first frame's result. The emulator runs 30 frames per
second. Unsupported actions and invalid values fail explicitly.

| Action | Value | Meaning |
| --- | --- | --- |
| `button.ID` | 0 / 1 | Release / hold a profile's case-sensitive button ID |
| `direction.left/right/up/down` | 0 / 1 | Joystick, finger, tilt or crank direction |
| `finger.contact` | 0 / 1 | Finger contact |
| `microphone` | 0 / 1 | Silence / profile's simulated microphone level |
| `microphone.level` | −32768…32767 | Explicit signed ADC sample |
| `motion.shake`, `motion.throw` | 1 | Start a timed gesture |
| `rotary.direction` | −1 / 0 / 1 | Turn backwards / stop / forwards |
| `rotary.speed` | 1–48000 | Contact transitions per emulated second |
| `rotary.turn` | −48000–48000 | Queue finite signed contact transitions |
| `sword.select` | 1…identity count | Select while fully withdrawn |
| `sword.depth` | 0…maximum depth | Set timed insertion target |
| `sword.hold` | 0 / 1 | Withdraw / fully insert |
| `selector.select` | 0…choice count−1 | Select an accessory |
| `release` | 1 | Release held inputs, cancel motion and hold sword at its current depth |

Optional identity fields are `romSha256`, `bootSha256`, `bootMode` (`independent` or
`reference`), `profileSha256`, `initialSave` (relative to the scenario) and `saveSha256`.
Recordings populate them; handwritten scenarios may omit them. An explicitly supplied
`--save` overrides `initialSave` but must still satisfy any recorded hash.

Assertions support `ram`, `pc`, `sleeping`, `resumed`, `rtcTicks`, `nonblack`, `video`,
`machine`, `audio` and `flash`. Operators are `eq`/`ne`, plus `ge`/`le` for numeric
observations. `expected` is a string; numeric values and RAM `address` accept `0x`
hexadecimal or decimal. RAM assertions and `--watch` only inspect plain RAM below
word address `0x7000`. An assertion failure exits 2 and writes diagnostics.

Legacy `FRAMES INPUTS` scripts and desktop `frame,button,down` CSV files are imported
through the same parser. Use JSON for device actions beyond button/direction holds.

## Named scenarios and checkpoint continuation

`--scenario NAME` selects a checked-in scenario from `scenarios/`:

| Name | Check |
| --- | --- |
| `boot` | Run 300 frames and capture startup; no universal playability assertion |
| `resume` | Require an actual restored running checkpoint, then run 60 frames |
| `chiikawa-setup` | Complete setup and assert the main-clock state at frame 1500 |
| `chiikawa-menu` | Complete setup, open the menu and assert its firmware state |
| `chiikawa-sleep-wake` | Complete setup, assert natural standby, hold center and assert visible wake |

The Chiikawa scenarios were exercised with the local original dump in independent
boot mode; their RAM assertions are specific to that firmware's layout.

`--export-save NEW_PATH` exports a new compact save after successful verification.
Use it with `--scenario resume --save NEW_PATH` to continue an investigation. Input
ROMs and saves are never written by the command-line tools. Host input models are
not saved in the compact container; use recordings to preserve an entire timed
interaction, rather than expecting an export to preserve an in-progress gesture.

## Find the first divergence

Record a detailed baseline before a behavior-preserving change:

```powershell
dotnet run --project tool/GeneralPlus.Replay -c Release -- --rom D:\Games\game.bin --script play.json --output artifacts/before --diagnostics
dotnet run --project tool/GeneralPlus.Replay -c Release -- --rom D:\Games\game.bin --script play.json --output artifacts/after --expect artifacts/before
```

Replay always writes `frames.csv`, `frames.jsonl` fingerprints, `metadata.json`,
`run.json` and `report.json`, plus screenshots at requested frames and the end.
`--diagnostics` also writes `frames.jsonl.gz`: a streaming identity header followed
by complete frame observations. Repeated runs create this archive automatically and
compare **every frame** against the first run, while retaining each frame's fastest
emulation time. Verification compares serialized machine state, external input
levels, full flash contents, pixels, PCM and machine counters. Matching instruction
counts alone never count as determinism.

Comparisons reject changed input identities and both shorter and longer traces.
A first-frame mismatch exits 2 and writes `divergence/` containing:

- `difference.json`: first differing completed frame, fingerprints and changed memory,
  palette and sprite words;
- `expected.json` / `actual.json`: CPU registers, flags and interrupt contexts,
  plus the latest 256 hardware-register accesses;
- expected/actual PNG screenshots, raw stereo signed 16-bit 48 kHz PCM and
  little-endian word-memory dumps;
- opaque `.state` diagnostic payloads, which are not loadable save files.

Hardware history records scheduler master ticks. Its PC is null because optimized
execution keeps PC in a local between scheduler callbacks; the debugger's per-step
CPU watchpoints report the instruction PC. Register history excludes direct palette
and sprite RAM accesses. State formats can change between revisions; compare matching
diagnostic formats and regenerate baselines when intentionally changing their layout.

`metadata.json` identifies ROM, BIOS, initial save, profile configuration and script by
hash. `run.json` records runtime/OS/architecture, source version and assembly hashes;
producer differences do not prevent comparing two builds. Diagnostic archives contain
private game state and captured graphics/audio and belong under ignored `artifacts/`.

Every replay also writes the second-level trace (`trace.txt`, or `--trace FILE`);
without a script it plays the attract input that `scripts/trace-roms.ps1` and
`scripts/compare-speed.ps1` use. A trace identifies a differing second, but cannot
retrospectively supply the missing frame-by-frame observations: use a detailed
baseline for first-frame diagnostics. Replay timing excludes snapshot and hashing
work, but for speed comparisons run without detailed diagnostics, as
`scripts/compare-speed.ps1` does.

## Check fast execution against stepping

`RunFrame` fast-forwards loops and executes decoded blocks; `StepInstruction`
executes every instruction literally. `--step-check` runs both side by side and
compares machine time, audio and the complete checkpoint after every frame, so a
fast-path bug shows as the first frame where they part:

```powershell
dotnet run --project tool/GeneralPlus.Replay -c Release -- --rom D:\Games\game.bin --script play.json --step-check
```

Use it to clear or blame the emulator's fast paths for a reported glitch, and
after changes to loop fast-forward, block execution or anything they skip. ROM
traces only cover the scripted attract input; a step-check covers whatever the
script plays. Stepping is many times slower, so keep runs to tens of seconds.

## Find where time goes

Work through these from the guest to the host:

1. `frames.csv` from any replay with `--output` gives each frame's host time,
   instructions, the instructions loop fast-forward accounted (`skipped`) and the
   managed bytes allocated (`allocated`). A game with few skipped instructions keeps
   the CPU busy; steady allocations mean garbage collections during play, which
   show as frame-time spikes in the browser.
2. The debugger's `profile FRAMES` names the busiest guest code and hardware
   registers, and `trace STEPS` prints a loop pass instruction by instruction with
   its accesses. Together they show whether a busy game is waiting on something
   (a register it polls) or doing real work (a pixel loop feeding the LCD):

   ```text
   play start.json
   profile 3
   trace 40
   ```

3. For the host side, profile a Replay run with the standard .NET tools, for
   example `dotnet-trace collect --profile dotnet-sampled-thread-time --format Speedscope -- dotnet tool/GeneralPlus.Replay/bin/Release/net11.0/GeneralPlus.Replay.dll --rom D:\Games\game.bin --script play.json`,
   and open the result in speedscope or PerfView. Time inlined into the CPU run
   loop is attributed to `RunFrame`. Allocation sampling (`--profile gc-verbose`)
   names allocating call sites, but it slows allocation-heavy code enough to
   inflate it in a CPU profile taken at the same time: profile CPU and allocations
   in separate runs.

## BenchmarkDotNet benchmarks

All benchmarks use BenchmarkDotNet's generated process, warm-up, sampling and
statistical reports, with `MemoryDiagnoser` for allocations and GC collections.
Use the standard BenchmarkDotNet CLI: `--list flat` lists benchmarks, `--job short`
selects a shorter measurement job, and `--artifacts artifacts/benchmarks` chooses
the report directory. The default directory is `BenchmarkDotNet.Artifacts/`.
`--job Dry` checks discovery, generated builds, setup and execution; its timing
results should not be used to judge optimizations.

The project uses BenchmarkDotNet 0.16.0-preview.2 for native .NET 11 support;
0.15.8 does not recognize this repository's runtime. The runner uses the default
toolchain and validators, with no custom timing or SDK selection.

Run the existing synthetic and ROM benchmarks in Release without a debugger:

```powershell
dotnet run --project src/GeneralPlus.Benchmarks -c Release -- --filter '*SyntheticBenchmarks*'

$env:GENERALPLUS_BENCHMARK_ROM = 'D:\Games\game.bin'
dotnet run --project src/GeneralPlus.Benchmarks -c Release -- --filter '*RomBenchmarks*'
```

For ROM benchmarks, optionally set `GENERALPLUS_BENCHMARK_BOOT` for reference-BIOS
mode and `GENERALPLUS_BENCHMARK_SAVE` to resume a save. Leave these variables unset
for independent boot without a save. Saves are copied and never modified.
Each operation emulates `Seconds` (currently four) from a freshly constructed
machine. `IterationSetup` resets the machine and loads images outside timing;
BenchmarkDotNet uses one invocation per iteration for these macrobenchmarks.
Reported time and allocations are per operation, not per emulated second.

See BenchmarkDotNet's [getting-started guide](https://benchmarkdotnet.org/articles/guides/getting-started.html)
and [setup/cleanup documentation](https://benchmarkdotnet.org/articles/features/setup-and-cleanup.html)
for the measurement lifecycle.

## Speed under WebAssembly and Native AOT

BenchmarkDotNet and `compare-speed.ps1` measure the desktop JIT. The browser runs
Mono's WebAssembly AOT code, which reacts differently to the same change: holding
the CPU state inline in the CPU object was 8% faster there and neutral on the JIT,
while explicit inlining of the flag updates was 9% faster under Native AOT only.
Judge CPU and core changes on all three runtimes; WebAssembly comes first.

`scripts/compare-runtimes.ps1` compares the working tree against a revision under
WebAssembly AOT (run by Node.js) and Native AOT, on any number of games: `-Rom`
with an optional `-Save` per ROM (an empty string for none), and every image
below `-RomDirectory` from independent boot:

```powershell
./scripts/compare-runtimes.ps1 -Rom D:\Games\game.bin -Save D:\Saves\game.sav -Baseline HEAD~1
./scripts/compare-runtimes.ps1 -RomDirectory D:\Games -Boot D:\Games\gpl951.bin -Runtime WasmCompiled -Quick
```

`-Runtime` selects `WasmCompiled` (guest code compiled to WebAssembly, as the
browser runs it, each build with its own translator), `Wasm` (interpreted) and
`Native`; all three by default. Each game runs at least `-Seconds` emulated
seconds per run, lengthened until a calibration run of the baseline takes
`-MinimumMs` of host time (1500 by default): a light game timed for only a
fraction of a second is dominated by host hiccups. `-Quick` runs 2 rounds of 2
runs of at least 4 emulated seconds and 750 ms, about a quarter of the default
time, for routine checks; recheck games whose change is not marked noise with
the defaults.

It publishes the benchmark once per build (one WebAssembly build serves both
WebAssembly runtimes) against each core, then runs every game on both: the
benchmark reads games and saves at run time. Baseline builds are cached in
**`artifacts/runtimes/baselines`**, one folder per runtime, baseline commit, toolchain (SDK, workloads, runtime identifier) and
benchmark sources, and reused by later comparisons against the same commit; the
script prints which it reuses or publishes. Delete that folder at any time to
reclaim the space. It alternates the builds over three rounds and prints, per
game and runtime, the emulated seconds per run, each build's fastest run
(interference only makes runs slower), the change, the noise (the larger of the
two builds' spreads from fastest to median run; a change within it is marked
`noise`) and whether both builds reach the same state, and a total per runtime. The WebAssembly
build uses the web app's AOT and `-O3` settings, so it measures the code browsers
run; Node.js runs it within a few percent of desktop Chromium. A save resumed at a
busy moment of play measures the CPU better than a title screen. Identical builds
differ by up to about 2-3%; use the defaults or more rounds for smaller effects,
and check frontend changes in the browser with `scripts/run-web.ps1`.

The benchmark can also be published and run by hand; the WebAssembly build reads
the game and save through Node.js:

```powershell
dotnet publish tool/GeneralPlus.RuntimeBench.Wasm -c Release --artifacts-path artifacts/runtimebench
cd artifacts/runtimebench/publish/GeneralPlus.RuntimeBench.Wasm/release/wwwroot
node --experimental-wasm-exnref main.mjs --game D:\Games\game.bin --save D:\Saves\game.sav --seconds 4 --runs 5
```

`--script SCENARIO` plays a shared-format input scenario from independent boot
on every run and times its last `--seconds`, so a measurement can cover gameplay
without a save. `scenarios/benchmarks/` holds one per device profile, named by the
profile's ID, that starts play from the title and keeps playing; the timed seconds
must fit inside it (8 seconds do for all of them). Check a new one with Replay's
screenshots (`--rom GAME --script scenarios/benchmarks/PROFILE.json --output DIR`)
before trusting its numbers: a missed button press leaves the game on its title.

`tool/GeneralPlus.RuntimeBench` is published with `-r win-x64` (or the host's
runtime identifier) for Native AOT and takes the same options. The WebAssembly build also accepts
`--compiled`, to time guest code compiled to WebAssembly. Checking compiled
against interpreted execution is `scripts/check-compiled.ps1`'s job (see
Verification). Compare variants as separate builds,
as the script does with a worktree: switching files in one tree between runs has
produced a false 5% difference.

## Inspect generated code

When a change does not measure as expected, look at what each compiler made of
the hot methods (`UnspCpu.ExecuteBlock` and `UnspCpu.Run`):

- **Desktop JIT:** set `DOTNET_JitDisasm=ExecuteBlock` (and `DOTNET_JitStdOutFile`)
  while running a Release build, for example a replay.
- **Native AOT:** publish with `-p:IlcGenerateMapFile=true` and disassemble the
  executable with `dumpbin -disasm:nobytes`, which takes labels from the PDB.
- **WebAssembly:** publish the benchmark with `-p:WasmNativeStrip=false` to keep
  function names, then disassemble one function with the `llvm-objdump` that the
  wasm-tools workload installs:

  ```powershell
  $objdump = Get-ChildItem "$env:ProgramFiles\dotnet\packs\Microsoft.NET.Runtime.Emscripten.*.Sdk.*" -Recurse -Filter llvm-objdump.exe | Select-Object -First 1
  $module = Get-ChildItem artifacts/runtimebench/publish -Recurse -Filter 'dotnet.native.*.wasm' | Select-Object -First 1
  & $objdump -d --no-show-raw-insn --disassemble-symbols=GeneralPlus_Core_GeneralPlus_Core_Cpu_UnspCpu_ExecuteBlock_GeneralPlus_Core_Cpu_UnspCpu_DecodedBlock_uint_int__int_ $module > artifacts/ExecuteBlock.txt
  node scripts/wasm-calls.mjs $module artifacts/ExecuteBlock.txt
  ```

  `llvm-nm` in the same folder lists the mangled names. `wasm-calls.mjs` prints
  the functions the disassembly calls, by name and count. For time per function,
  run the benchmark under `node --cpu-prof`; Node.js attributes WebAssembly time to
  whole functions, not instructions.

What to look for:

- **Calls to small helpers.** The AOT compilers inline less than the JIT. A
  one-line helper that appears as a `call` in a hot method is a candidate for
  `[MethodImpl(MethodImplOptions.AggressiveInlining)]`; keep it only if it
  measures, since inlining also grows the method.
- **Delegate wrappers** (`wrapper_delegate_invoke_*`). Mono calls every delegate
  through a generated wrapper; a virtual call on an abstract class avoids it.
- **Null checks** (`i32.eqz` then `br_if` to a `throw_nullref` call). WebAssembly
  cannot trap on a null address, so Mono tests references it cannot prove
  non-null, including references reloaded from fields. State reached from `this`
  needs fewer checks than state reached through other objects.
- **Dynamic PGO** (desktop JIT only). A change that saves work can still make
  one game slower under the JIT, because the profile it gathers leads to a
  worse-optimized hot loop. Rerun with `DOTNET_TieredPGO=0`: if the
  difference disappears, it is PGO, not the change. Known cases: one game runs
  4-5% slower with the event-edge block executor active, another 9-36% slower
  with loop recording through decoded blocks, though it records little; both
  are neutral without PGO and under Native AOT and WebAssembly. Which JIT
  decision causes them is not known.

## Test the Android link

Two Android emulators on one PC link over the emulator's virtual Bluetooth, so the
Bluetooth link and a whole device-to-device exchange run without phones or taps.

**Emulators.** Install the emulator and an image into a per-user SDK (the SDK under
Program Files needs administrator rights), then define two devices:

```powershell
$sdk = "$env:LOCALAPPDATA\Android\Sdk"
& "C:\Program Files (x86)\Android\android-sdk\cmdline-tools\12.0\bin\sdkmanager.bat" "--sdk_root=$sdk" emulator platform-tools "system-images;android-35;google_apis;x86_64"
```

`avdmanager` only sees its own SDK, so write `%USERPROFILE%\.android\avd\gp-link-a.ini`
(`path=` the `.avd` folder, `target=android-35`) and `gp-link-a.avd\config.ini` by hand
(`image.sysdir.1=system-images/android-35/google_apis/x86_64/`, `abi.type=x86_64`,
`hw.lcd.width=1080`, `hw.lcd.height=2400`, `hw.lcd.density=420`, `hw.ramSize=3072`),
and the same for `gp-link-b`. Start both with `ANDROID_SDK_ROOT` set to that SDK:
`emulator -avd gp-link-a -port 5554` and `emulator -avd gp-link-b -port 5556`.
They boot in about a minute and appear to adb as `emulator-5554` and `emulator-5556`.

**Launch extras.** The app opens a game without the file picker when started with
`--es rom NAME`, optionally `--es save NAME` and `--es link host|join`; names are files
in the app's own folder, `/sdcard/Android/data/io.github.scarletkuro.generalplus/files`,
where `adb push` can write. The launcher activity's name is generated, so resolve it
with `adb shell cmd package resolve-activity --brief io.github.scarletkuro.generalplus`
and start it with `adb shell am start -n ACTIVITY --es rom ...`.

**Bluetooth alone.** `scripts/test-android-transport.ps1` starts the app's link test
mode (`--es linktest host|join --ei rate N --ei size N`) on two devices: no game, just
numbered packets both ways at each rate and size in `-Profiles` (`60x100` is 60 packets
a second of 100 bytes). It prints, per device, packets sent and received, sequence
numbers lost, the longest silence and the most data left waiting, in a few minutes for
a sweep. Two emulators carry 120 packets of 240 bytes a second each way without loss;
an exchange needs about 3 KB/s at its busiest.

**A whole exchange.** `scripts/test-android-link.ps1 -Rom ROM -Save SAVE` pushes the
ROM and a save on the talk/listen screen to both devices, links them, presses Talk on
the first and Listen on the second (`-TalkPoint`, `-ListenPoint`; the defaults suit the
emulators above), and saves screenshots and both link logs to `artifacts/android-link`.
On phones the save's talk/listen screen can time out before the link opens, so the
presses may miss.

Both apps log the link to logcat under `GeneralPlusLink` at warning level (some phones
drop informational app logs): link events and, every five seconds, tone changes sent,
received and late, frames held for the slower device, and bytes sent, received and
queued. Some phones refuse `pm grant` and `svc power stayon` from adb; allow Bluetooth
once in the app there and keep the screen on, since a screen that turns off pauses the
app. One phone tested (Android 10) received perfectly but could not transmit in either
role, not even to a PC, so a phone that fails the transport test with every other
partner will not link.

## Verification

`scripts/verify.ps1` builds the solution, runs core tests, diagnostics/tool tests and
synthetic regressions, plus desktop checks on Windows. The diagnostics tests use
synthetic images; CLI tests verify success/failure exits, archives and traces.
Windows recording tests exercise buttons, finger, microphone, motion, sword, rotary
and selector input through the desktop and replay the resulting scenarios headlessly.

Generated WebAssembly cannot run in desktop tests; generated IL can, and
`ILCompilationTests` run the check's programs against it. `scripts/check-compiled.ps1`
(or `scripts/verify.ps1 -CompiledCode`) checks both backends (`-Backend Wasm, IL`):
it builds `tool/GeneralPlus.CompilationCheck.IL` for the desktop JIT and publishes `tool/GeneralPlus.CompilationCheck`
once and runs it under Node.js: regression programs for cases found in review,
random programs from hostile register values compared at every marker write, and,
with `-RomDirectory`, every game image compiled and interpreted side by side,
compared after every frame. Run it after any change to the translator or to
compiled execution; see `tool/GeneralPlus.CompilationCheck/README.md`.

For optional disassembler parity against the standalone C++ reference, run
`node scripts/verify-disassembler.cjs PATH_TO_NATIVE_DISASM`. It generates synthetic
images and compares 702,245 decoded instructions over all base opcodes with three
extension patterns and every extended instruction. Node.js and the native reference are only needed for this optional
check. Maintain the C# disassembler directly; normal .NET tool use requires neither.
