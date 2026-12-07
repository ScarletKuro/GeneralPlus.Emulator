# Runtime benchmark

Measures emulation speed as the ahead-of-time runtimes run it: Native AOT
(`GeneralPlus.RuntimeBench`) and WebAssembly AOT under Node.js
(`GeneralPlus.RuntimeBench.Wasm`, which compiles the same sources with the web
app's optimization settings). Each run emulates a number of seconds from a fresh
machine; the program prints the end state, which every run must reach, and the
median host time.

The game, an optional save and the board profiles are embedded at build time,
because WebAssembly under Node.js has no host file access:

```powershell
dotnet publish tool/GeneralPlus.RuntimeBench.Wasm -c Release -p:BenchmarkRom=D:\Games\game.bin -p:BenchmarkSave=D:\Saves\game.sav --artifacts-path artifacts/runtimebench
cd artifacts/runtimebench/publish/GeneralPlus.RuntimeBench.Wasm/release/wwwroot
node --experimental-wasm-exnref main.mjs --seconds 4 --runs 5
```

For Native AOT, publish `tool/GeneralPlus.RuntimeBench` with the same properties
and `-r win-x64` (or the host's runtime identifier), then run the executable with
the same options. Output:

```text
state=5f69f425e0a759b6/1323331594
median_ms=2792 min_ms=2783 runs=2783 2792 2794
```

`state` is a hash of RAM and the frame buffer with the instruction count. The
program exits 1 for bad options or a missing game, and 2 if a run ends in a
different state. `-p:GeneralPlusRoot=DIR/` builds against another source tree's
core, which `scripts/compare-runtimes.ps1` uses to compare a revision with the
working tree. See `docs/DEVELOPMENT_TOOLS.md` for that script and for inspecting
the generated code.

The WebAssembly build can also run guest code compiled to WebAssembly
(`docs/WASM_RECOMPILER.md`). `--compiled` times compiled execution and prints how
many blocks compiled. `--verify FRAMES` runs a compiled and an interpreted machine
side by side and compares machine time, audio and the full checkpoint after every
frame, exiting 2 at the first difference. Desktop tests cannot run generated code,
so this is how translations are checked: run it after any change to the translator.
