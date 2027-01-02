# Runtime benchmark

Measures emulation speed as the ahead-of-time runtimes run it: Native AOT
(`GeneralPlus.RuntimeBench`) and WebAssembly AOT under Node.js
(`GeneralPlus.RuntimeBench.Wasm`, which compiles the same sources with the web
app's optimization settings). Each run emulates a number of seconds; the program
prints the end state, which every run must reach, and the median host time.

`--game` and the optional `--save` are read at run time, so one published build
runs any game; the WebAssembly build reads them through Node.js
(`wwwroot/main.mjs`), as .NET there sees only an in-memory file system. The
board profiles are embedded at build time; a ROM that none of them lists runs on the default
board for its chip, with a warning:

```powershell
dotnet publish tool/GeneralPlus.RuntimeBench.Wasm -c Release --artifacts-path artifacts/runtimebench
cd artifacts/runtimebench/publish/GeneralPlus.RuntimeBench.Wasm/release/wwwroot
node --experimental-wasm-exnref main.mjs --game D:\Games\game.bin --save D:\Saves\game.sav --seconds 4 --runs 5
```

For Native AOT, publish `tool/GeneralPlus.RuntimeBench` with `-r win-x64` (or the
host's runtime identifier), then run the executable with the same options. For the
JIT, build it with `-p:PublishAot=false`; there `--compiled` runs game code as
generated IL, as the desktop and Android apps do. Output:

```text
state=5f69f425e0a759b6/1323331594
median_ms=2792 min_ms=2783 runs=2783 2792 2794
```

`--script SCENARIO` plays an input scenario in the shared format
(`docs/DEVELOPMENT_TOOLS.md`) as Replay plays it and times only its last
`--seconds`: the scenario reaches gameplay first. That part is played once; each run
then rewinds the same machine to the first timed frame, keeping its compiled code, as
in continued play. If the timed frames write to the cartridge, or the board has an input that moves over
time, such as an encoder or motion sensor, the machine cannot be rewound: runs then play the scenario from the start, and `replayed_runs` counts them.
Without a scenario every run boots a fresh machine, so its time includes startup.
`scenarios/benchmarks/` has gameplay scenarios for many of the devices, for example:

```powershell
node --experimental-wasm-exnref main.mjs --game D:\Games\game.bin --script scenarios/benchmarks/arcade-tetris.json --seconds 8 --runs 3 --compiled
```

`state` is a hash of RAM and the picture with the instruction count. For GPL162xx games it
covers the whole machine, including external RAM, so it also differs between builds that
save a different set of machine state. The
program exits 1 for bad options or an unreadable game or save, and 2 if a run ends in a
different state. `-p:GeneralPlusRoot=DIR/` builds against another source tree's
core, which `scripts/compare-runtimes.ps1` uses to compare a revision with the
working tree. See `docs/DEVELOPMENT_TOOLS.md` for that script and for inspecting
the generated code.

The WebAssembly build can also run guest code compiled to WebAssembly
(`docs/RECOMPILER.md`). `--compiled` times compiled execution and prints how
many blocks compiled. Checking compiled against interpreted execution is
`tool/GeneralPlus.CompilationCheck`'s job.
