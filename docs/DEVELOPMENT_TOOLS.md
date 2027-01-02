# Reproducing and investigating emulator behavior

The [guest debugger](../tool/GeneralPlus.Debug/README.md) and
[Replay](../tool/GeneralPlus.Replay/README.md), which also records the per-second
traces of whole-ROM verification, share the diagnostics library under
`src/GeneralPlus.Diagnostics`. The frontends and replays use
`GeneralPlus.Devices.DeviceInputs` for timed board inputs.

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
| `motion.shake`, `motion.throw`, `motion.jump` | 1 | Start a timed gesture; a device with `flip` or `lean` only has the shake |
| `lever.brake`, `lever.power` | 0 / 1 / 2 | Set brake to released, light or full, or power to off, slow or fast. Both positions persist through `release`. |
| `motion.swing` | 0 / 1 / 2 / 3 | Swing a sword (`lean.aimButton`) once to the left, right, up or down |
| `mat.jump`, `mat.home` | 1 | Jump once on a foot mat / press its Home button |
| `motion.hold` | 0 / 1 | Stop / keep shaking a device with `motionContact`, or spinning a sword |
| `motion.phone` | 0 / 1 | Stop following the phone's movement / take its current hold as straight |
| `motion.tilt` | −100…100 | Lean a device with `flip` left (negative) or right, and hold it there |
| `motion.flip` | 0 / 1 | Turn a device with `flip` or `lean` the right way up / upside down, which releases its buttons |
| `rotary.direction` | −1 / 0 / 1 | Turn backwards / stop / forwards; a handle with detents moves by whole clicks |
| `rotary.speed` | 1–48000 | Contact transitions per emulated second |
| `rotary.turn` | −48000–48000 | Queue finite signed contact transitions |
| `sword.select` | 1…identity count | Select while fully withdrawn |
| `sword.depth` | 0…maximum depth | Set timed insertion target |
| `sword.hold` | 0 / 1 | Withdraw / fully insert |
| `selector.select` | 0…choice count−1 | Select an accessory |
| `selector.depth` | 0…encoder `maximumPosition` | Push the selected accessory in to this depth |
| `release` | 1 | Release held inputs, cancel motion and hold sword at its current depth |

Optional identity fields are `romSha256`, `bootSha256`, `bootMode` (`independent` or
`reference`), `profileSha256`, `initialSave` (relative to the scenario) and `saveSha256`.
They are checked when present. An explicitly supplied
`--save` overrides `initialSave` but must still satisfy its hash.

Assertions support `ram`, `pc`, `sleeping`, `resumed`, `rtcTicks`, `nonblack`, `video`,
`machine`, `audio` and `flash`. Operators are `eq`/`ne`, plus `ge`/`le` for numeric
observations. `expected` is a string; numeric values and RAM `address` accept `0x`
hexadecimal or decimal. RAM assertions and `--watch` only inspect the selected chip’s plain RAM
(below word address `0x7000` on GPL951xx). An assertion failure exits 2 and writes diagnostics.

Legacy `FRAMES INPUTS` scripts and `frame,button,down` CSV files are imported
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
Saves of the tools carry no host time, so an app that opens one does not advance its clock.
Use it with `--scenario resume --save NEW_PATH` to continue an investigation. Input
ROMs and saves are never written by the command-line tools. Host input models are
not saved in the compact container; use a scenario to preserve an entire timed
interaction, rather than expecting an export to preserve an in-progress gesture.

## Find the first divergence

Record a detailed baseline before a behavior-preserving change:

```powershell
dotnet run --project tool/GeneralPlus.Replay -c Release -- --rom D:\Games\game.bin --script play.json --output artifacts/before --diagnostics
dotnet run --project tool/GeneralPlus.Replay -c Release -- --rom D:\Games\game.bin --script play.json --output artifacts/after --expect artifacts/before
```

A run first removes what an earlier replay wrote into its output directory, so an archive
always belongs to the report beside it. Replay always writes `frames.csv`, `frames.jsonl` fingerprints, `metadata.json`,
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

## Compare the GPL162xx internal ROM's replacement with the ROM

Three GPL162xx handhelds call their chip's internal ROM, whose work the emulator does itself
(`InternalServices`). `tool/GeneralPlus.InternalRomCheck` needs a dump of that ROM, which
neither the emulator nor its tests do, and plays scenarios on two machines, one with each:

```powershell
dotnet run -c Release --project tool/GeneralPlus.InternalRomCheck -- GAME INTERNAL-ROM scenarios/bornkid-218-in-1-titles.json --allow-voices 2
dotnet run -c Release --project tool/GeneralPlus.InternalRomCheck -- GAME INTERNAL-ROM scenarios/benchmarks/bornkid-218-in-1.json --allow-voices 2
dotnet run -c Release --project tool/GeneralPlus.InternalRomCheck -- GAME INTERNAL-ROM scenarios/bornkid-218-in-1-unattended.json --allow-voices 3
dotnet run -c Release --project tool/GeneralPlus.InternalRomCheck -- GAME INTERNAL-ROM scenarios/pcp-8718-titles.json --allow-voices 2
dotnet run -c Release --project tool/GeneralPlus.InternalRomCheck -- GAME INTERNAL-ROM scenarios/benchmarks/pcp-8718.json --allow-voices 2
```

Every note and every recorded voice needs one of its own in the other recording, at most 15
frames apart. A voice has to have the same samples and, if it was not cut, the same
end: the ROM notices it less than a piece of 88 samples later, and never earlier. A
note has to last as long: within a beat of its song if the song released it, or about a frame if
the program cut it. Any missing or additional note fails the check. Voices may differ by the given share, none by
default: which one a game plays depends on the exact moment of a button. Of the second
scenario's 183 voices the model misses one and plays one other; the ROM compared with itself,
buttons three frames later, misses 15 and plays 18 others. When a busy program is late, the ROM plays a
piece of 88 samples again; the services never do, and the check counts how often that happens.

The third scenario leaves a game alone for over a minute: wrong times of the services add up
there, and the pictures part for good.

The last two scenarios, which the PCP 8728 has too, press their buttons at moments that do not decide anything. A frame
earlier or later, a menu's last sound plays in one recording only, or a ship just misses an
enemy in one and hits it in the other. If a new scenario fails, move its buttons by a few frames
first: a difference that moves with them is such a case, one that stays is an error.

Pictures are only counted, for the same reason; `--pictures FOLDER` writes every tenth one of
both to look at. Run the check after a change to the services.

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

## Reverse engineer a game

To understand how a game works, for documentation, a translation or a native
re-creation, the [guest debugger](../tool/GeneralPlus.Debug/README.md) offers:

- `disasm` with the vendor's register names, checked against the CPU for nearly every opcode
- `xref` for the code that may use an address, and `watch` with `hits` for the accesses that happen
- `profile` for the busiest code and the hardware registers it uses
- `label` and `--labels FILE` to name functions and variables and keep the names
- `video` and `sound` to see what is on screen and which channels play
- `bookmark` to try something and return

Look at memory while the game runs instead of at the image file: games copy code
into RAM and switch flash banks, so an address means what is mapped there at that moment.

To read a game as C code, follow [Decompile a game](DECOMPILING.md).
After changing the [Ghidra module](../tool/GeneralPlus.Ghidra/README.md), compare it with the emulated CPU:

```powershell
./scripts/check-ghidra.ps1 -Ghidra C:/path/to/ghidra -JavaHome C:/path/to/jdk
```

To check a re-creation against the original, record the original with Replay from an
input scenario: screenshots, watched RAM and per-second traces.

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
`Native`; all three by default. GPL162xx games run from writable memory and are never compiled,
so `WasmCompiled` times the interpreter for them and says so. Each game runs at least `-Seconds` emulated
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
without a save. `scenarios/benchmarks/` holds one for many of the device profiles, named by the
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

## Browser saves

`scripts/check-web-saves.mjs` runs the published web app in a headless Chromium browser with a small
game it makes itself, so it needs no ROM: save, reload and resume, open a file that is no game, import
a save, during which the game must stand still, restore the previous one, export and import while storing
fails, and import when the save's card cannot be read. CI runs it. AOT is not needed:

```powershell
dotnet publish src/GeneralPlus.Web -c Release -p:RunAOTCompilation=false -o artifacts/web-check
node scripts/check-web-saves.mjs BROWSER_EXE artifacts/web-check/wwwroot
```

## Look through every device's interface

`scripts/audit-interface.ps1` takes a picture of every device profile's interface in every
layout and writes `audit/index.html` (ignored by git) to look through them: the Android app
and a phone's browser, upright and sideways, large and small, with and without fullscreen,
a computer's browser, and the menus and dialogs. Its first entry, `opening`, belongs to no device:
the start screen, the question for an unknown ROM, a ROM that does not open, and choosing,
importing and removing device profiles (`scripts/audit-opening.mjs`). It needs no ROM and no emulator:
`tool/GeneralPlus.InterfacePreview` serves the real shared interface with an empty host behind it.

```powershell
./scripts/audit-interface.ps1                               # every device
./scripts/audit-interface.ps1 -Profile behero, punirunes    # only these; the others stay as they were
./scripts/audit-interface.ps1 -Profile opening               # only opening a ROM and the profile dialogs
./scripts/audit-interface.ps1 -RomDirectory D:\Roms         # first take a picture of each game, for its screen
./scripts/audit-interface.ps1 -Serve                        # only start the preview, to use the controls by hand
```

The page marks controls that leave the screen or overlap, menus and dialogs that do not fit, and
every picture that differs from the last audit, with the old one beside it. So run it before and
after a change to a layout. Game pictures are kept in `audit/pictures/PROFILE_ID.png`; replace one
by hand for a better screen. The Android layouts are the app's page in a desktop browser: the
phone's own font size and screen cutouts are not in them.

## Check the touch interface on phones

`scripts/check-touch-layout.ps1` checks the shared touch interface for each ROM on a
phone-sized viewport in the four states the browser and Android reach: portrait and
landscape, each with and without fullscreen (Android always uses the fullscreen layout).
It starts the web app with `dotnet run` (no AOT; layout does not need speed), loads each ROM
through the real file input in headless Chromium, presses the real fullscreen button, opens
any accessory panel and the help dialog, saves a screenshot of every state and fails when a visible control
leaves the screen or a panel does not fit. Controls inside a scrolling list count as
reachable when the list itself is on screen.

```powershell
./scripts/check-touch-layout.ps1 -Rom D:\Roms\game.bin, D:\Roms\other.bin -Output artifacts/touch-check
```

`-Width`/`-Height` set the portrait size (default 390×844); `-Browser` selects a
Chromium-based browser (default: Playwright's Chromium, then Chrome); the output directory
must be new. Run it from a PowerShell session: `pwsh -File` does not split comma lists.
The check cannot judge arrangement, such as a control on the wrong side or a panel covering
the wrong things, so look at the screenshots as well. Check every board the change touches,
plus one buttons-only board and one with a side control, for regressions.

## Test the internet link

Two browsers link on one PC: open the web app in two windows, not two tabs, because a hidden
tab gets no frames. An Android emulator links with a browser only when the browser does not
hide its address behind a `.local` name, which the emulator's network cannot look up: start
it with `--disable-features=WebRtcHideLocalIpsWithMdns`. Neither shows whether two home
or mobile networks let a direct connection through.

## Test the Android link

Two Android emulators on one PC link over the emulator's virtual Bluetooth. Install
the emulator into a per-user SDK (the one under Program Files needs administrator rights):

```powershell
$sdk = "$env:LOCALAPPDATA\Android\Sdk"
& "C:\Program Files (x86)\Android\android-sdk\cmdline-tools\12.0\bin\sdkmanager.bat" "--sdk_root=$sdk" emulator platform-tools "system-images;android-35;google_apis;x86_64"
```

`avdmanager` only sees its own SDK, so write `%USERPROFILE%\.android\avd\gp-link-a.ini`
(`path=` the `.avd` folder, `target=android-35`) and `gp-link-a.avd\config.ini`
(`image.sysdir.1=system-images/android-35/google_apis/x86_64/`, `abi.type=x86_64`,
`hw.lcd.width=1080`, `hw.lcd.height=2400`, `hw.lcd.density=420`, `hw.ramSize=3072`)
by hand, and the same for `gp-link-b`. Start them with `ANDROID_SDK_ROOT` set to that
SDK: `emulator -avd gp-link-a -port 5554` and `emulator -avd gp-link-b -port 5556`.

The app opens a game without the file picker when started with `--es rom NAME`,
optionally `--es save NAME` and `--es link host|join`; names are files in
`/sdcard/Android/data/io.github.scarletkuro.generalplus/files`. With `--es linktest
host|join` it runs no game and sends numbered packets over the link instead.

- `scripts/test-android-transport.ps1` measures the Bluetooth link alone: packets
  sent, received and lost, and the longest silence, for each `-Profiles` rate and size.
- `scripts/test-android-link.ps1 -Rom ROM -Save SAVE` runs a whole exchange: the save
  must be on the talk/listen screen; screenshots and logs go to `artifacts/android-link`.
  For games without that screen, add `-JoinSave`: the host's save must be about to send
  and the joiner's waiting to receive, and the script touches nothing.

Both take `-Devices` (host first) for phones. The app logs the link to logcat under
`GeneralPlusLink`. A phone or emulator whose Bluetooth stack has got stuck connects but
sends nothing; turning Bluetooth off and on may not help, but rebooting does.

## Verification

`scripts/verify.ps1` builds the solution and, where its workload is installed, the Android app,
then runs every test project and the synthetic regressions, including the desktop app's
window on a headless display. The device tests cover profiles, board identities, inputs, links and the card library; the diagnostics tests
use synthetic images; CLI tests verify success/failure exits, archives and traces.

Generated WebAssembly cannot run in desktop tests; generated IL can, and
`ILCompilationTests` run the check's programs against it. `scripts/check-compiled.ps1`
(or `scripts/verify.ps1 -CompiledCode`) checks both backends (`-Backend Wasm, IL`):
it builds `tool/GeneralPlus.CompilationCheck.IL` for the desktop JIT and publishes `tool/GeneralPlus.CompilationCheck`
once and runs it under Node.js: regression programs for cases found in review,
random programs from hostile register values compared at every marker write, and,
with `-RomDirectory`, every game image compiled and interpreted side by side,
compared after every frame. Run it after any change to the translator or to
compiled execution; see `tool/GeneralPlus.CompilationCheck/README.md`.

The disassembler is checked against the CPU: `ListingExecutionTests` runs every opcode
and compares what happened with what its listing says (see [CPU](CPU.md#disassembler)).
