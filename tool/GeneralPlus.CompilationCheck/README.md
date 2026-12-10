# Compilation check

Checks the WebAssembly the recompiler generates (`docs/WASM_RECOMPILER.md`)
against the interpreter. Desktop tests cannot run generated code, so this runs
under Node.js as WebAssembly AOT, with the web app's optimization settings and
the browser's block compiler.

Usually run through the script, which publishes once (a few minutes) and runs
the regression programs, random programs from hostile register values (whose
registers are compared at every marker write), and, with `-RomDirectory`, every
game image:

```powershell
./scripts/check-compiled.ps1 -RomDirectory D:\Games -Boot D:\Games\gpl951.bin -Frames 600
```

`scripts/verify.ps1 -CompiledCode` runs the same (`-CompiledFrames` sets the
frame count). By hand, after publishing:

```powershell
dotnet publish tool/GeneralPlus.CompilationCheck -c Release --artifacts-path artifacts/compilation-check
cd artifacts/compilation-check/publish/GeneralPlus.CompilationCheck/release/wwwroot
node --experimental-wasm-exnref main.mjs regressions
node --experimental-wasm-exnref main.mjs verify D:\Games\game.bin --save D:\Saves\game.sav --frames 150
```

- `regressions` runs small boot-ROM programs for cases found in review,
  compiled and interpreted, compared after every frame. A program fails too if
  nothing compiled or its observation point was never reached.
- `verify GAME` runs the game compiled and interpreted side by side from
  independent boot (or from the save's session with `--save`) for `--frames`
  frames (600 by default), comparing machine time, audio and the full
  checkpoint after every frame. It prints how many blocks compiled.

Games and saves are read through Node (`wwwroot/main.mjs`), so one published
build checks any game. Exit codes: 0 when everything matches, 1 for bad
arguments, an unreadable file or no compiler, 2 at the first difference.
