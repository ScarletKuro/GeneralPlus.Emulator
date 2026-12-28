# Recompiler

Frequently executed guest code can run as code generated at run time, with
exactly the interpreter's semantics. One translator turns decoded blocks into
functions; two backends make them runnable:

- **WebAssembly** in the browser worker. Players can turn it off under Options,
  Emulation ("Compile game code"), also while a game runs; the option is grayed
  out where the browser cannot run generated code.
- **IL** for the JIT, on the desktop and Android CoreCLR.

The browser, the Android app and the desktop app (`GeneralPlus.Player`) use one.
Without a compiler, as in the tools by default and always under Native AOT, the CPU
interprets everything.

## Why

A display-bound game ran at half speed on a phone (Snapdragon 695, Chrome):
gameplay frames took 65 ms against a 33 ms budget. Profiling on the device
showed the emulation worker saturated and 97% of its time in the emulator core,
about 69% interpreting CPU instructions and 16.5% in the register access path.
Interpreter tuning had already gone far (decoded blocks, loop fast-forward,
inline CPU state); nothing left in it could give the 2x the phone needed. With
the WebAssembly backend that game runs at full speed on that phone (29-33 fps,
from 12-15).

A low-end phone (Kirin 710F) still falls short in the browser. Native CoreCLR
in an Android app interprets the same puzzle game at 85% of full speed and runs
it at 213% with the IL backend.

## Decisions and the alternatives measured

Every choice below was made after a prototype or measurement; the numbers are
from Node.js unless noted.

| Question | Chosen | Rejected, and why |
| --- | --- | --- |
| How C# calls generated WebAssembly | A small C function linked into the runtime (`compiled_code.c`, `NativeFileReference`) calls the function-table entry; C# reaches it with `[DllImport]` and `[SuppressGCTransition]`: 11 ns per call | A C# `delegate* unmanaged` to the table index: 40-58 ns, Mono's unmanaged-call path. A JavaScript call: 76 ns. A plain C# call costs 5 ns for comparison. |
| How generated code reaches C# for an access it cannot do | It returns an exit reason; C# runs that one instruction and calls the code again: about 11 ns each way | Calling an `[UnmanagedCallersOnly]` C# method from generated code: 82 ns per call, and incompatible with `SuppressGCTransition`. |
| What to compile | Decoded blocks, the units the interpreter already uses, with an entry at every instruction | Whole traces or functions: more machinery, and blocks already carry exact cycle and pipeline data. |
| Loops | A block's own taken jump back to its start runs the block again inside the call, within bounds C# computes | Returning at every iteration: one call per loop pass made compiled code slower than the interpreter on short loops. |
| Register accesses | Classified from the existing register declarations; stable reads cached per call, plain stores direct, LCD strobes batched within the call | Exiting at every access: a hand-specialized version of the hot loops reached only 1.65x with exits free, about 1.4x with their cost, because one loop makes three register accesses per pixel. Calling peripheral handlers directly from generated code: see the 82 ns above. |
| Batched writes | Applied by C# as soon as the call returns, before anything else runs | A queue that persists across calls or edges: it would need flushing before interrupts, events, DMA, rendering and checkpoints, a second synchronization mechanism next to the scheduler. |
| Optimizing the I/O path instead | Not as a solution | With the CPU still interpreted the I/O path is 16.5% of the time; delegates replaced by function pointers in the hottest handlers changed nothing measurable. |
| Where the translator lives | Its own project, `GeneralPlus.Compilation`, referencing Core through a small public contract; it writes through an abstract stack-machine emitter (`CodeEmitter`) that each backend implements | In Core beside the decoder: nothing would stop Core from coming to depend on a code format. `InternalsVisibleTo` from Core: the boundary would hold only by convention. A translator per backend: the instruction semantics would exist twice and drift apart, which is how width and status-register bugs entered new execution paths before. |
| Between blocks | Chaining: at the end of a block, generated code looks the next address up in the CPU's chain table and, where the run loop would only start that block, sets the context up for it and returns its function negated; the backend's call loop calls it | Returning to C# after every block: a title screen made 58 million block runs per 8 emulated seconds, the interpreted ones averaging 3.6 instructions, and paid the entry cost on each. Links per exit site: every release would have to find and undo the links into a block, where a table slot is simply cleared. |
| Blocks that gain nothing | Reviewed after 256 compiled runs and interpreted for a while when exits and entry costs outweigh the compiled instructions, then reviewed again | Compiling every eligible block: a title screen with calls and pushes in its hot blocks ran 33% slower compiled. Rejecting for good: loop lengths change between startup and play, so an early verdict can remove the speedup. |
| IL methods | Static methods in collectible dynamic assemblies, called through function pointers | `DynamicMethod`: never tiered, so the JIT compiles it fully optimized on the emulation thread, about 1.5 ms per block, and most games ran slower. |
| When IL blocks compile | On another thread, interpreting the block until its code is ready; when the CPU discards the block first, the queued compilation is skipped | On the emulation thread: a new scene brings in hundreds of blocks within seconds, and on a low-end phone frames took up to 263 ms. A higher threshold: fewer stalls, not none. Leaving such a phone to interpret: the puzzle game then misses nearly every frame. |

## How it works

### Components

| Component | Location | Role |
| --- | --- | --- |
| Compiler contract | `src/GeneralPlus.Core/Cpu/Compilation/` (`BlockCompiler`, `BlockInstruction`, `UnspArchitecture`, `CompiledContext`, `CompiledExit`, `ChainTable`), with the chip's `UnspMemoryLayout` passed to each compile | What Core gives a block compiler and expects from generated code; no code format. |
| Compiled execution | `UnspCpu.Compilation.cs`, `UnspCpu.Chaining.cs` | Compiles blocks, runs them with the block executor's semantics, handles exits, queued writes, chaining and the review. |
| Register classification | `CpuBus` virtual members, `MemoryBus.Compilation.cs`, `RegisterMap.MapQueuedWrite` | What compiled code may do with each register. |
| Translator | `src/GeneralPlus.Compilation/` (`BlockTranslator`, `CodeEmitter`, `StackOp`, `CodeType`) | Turns a decoded block into one function, written through a backend's emitter. |
| WebAssembly backend | `src/GeneralPlus.Compilation.Wasm/`, `BrowserBlockCompiler`, `compiled-code.js` and `compiled_code.c` (Web) | Encodes modules, installs them into the runtime and calls them. |
| IL backend | `src/GeneralPlus.Compilation.IL/` (`ILBlockCompiler`, `ILCode`) | Emits blocks as IL for the JIT. |

Project references point one way: Core knows only the contract, the
translator knows Core, and each backend knows the translator. Hosts choose a
backend.

```mermaid
flowchart BT
    core["GeneralPlus.Core<br/>CPU, bus, compiler contract"]
    translator["GeneralPlus.Compilation<br/>BlockTranslator, CodeEmitter"]
    wasm["GeneralPlus.Compilation.Wasm<br/>module writer, WasmBlockCompiler"]
    il["GeneralPlus.Compilation.IL<br/>ILCode, ILBlockCompiler"]
    web["GeneralPlus.Web<br/>BrowserBlockCompiler"]
    wasmChecks["CompilationCheck, RuntimeBench.Wasm"]
    apps["GeneralPlus.Mobile, GeneralPlus.Player"]
    ilChecks["CompilationCheck.IL, RuntimeBench,<br/>Compilation.Tests"]
    translator --> core
    wasm --> translator
    il --> translator
    web --> wasm
    wasmChecks --> wasm
    apps --> il
    ilChecks --> il
```

### Compiling a block

A block is compiled after the backend's `CompileThreshold` runs (64 for
WebAssembly, 1024 for IL) when it starts with at least three translatable
instructions (`BlockTranslator.CanTranslate` lists the forms). Blocks continue
past their loops' jumps, so an untranslated instruction late in a block is
often never reached; it becomes an exit there.

The function takes the address of the CPU's context block (`CompiledContext`)
and returns a `CompiledExit`, or the next block's handle negated to chain.
Compiled code is dropped with its decoded block, so it is invalidated exactly
where decoded blocks are (flash writes to sectors holding decoded code,
configuration changes, resets, checkpoint loads), and released when a block is
evicted or the CPU's compiler is cleared. Each CPU owns its context block,
queue, chain table and muted-loop tables, pinned for its lifetime, so their
addresses are written into the context once; the context's address slots are 8
bytes, of which WebAssembly reads the low half.

### Translation

- Guest registers live in locals, loaded on entry and stored once at the end.
  Registers stay 16 bits wide as in the interpreter: a data-segment step wraps
  DS within SR, and operands are read as 16 bits.
- Flags follow the interpreter's formulas; a conditional jump tests the
  interpreter's own condition table, folded into a 16-bit constant per jump.
- A branch table at the start enters at any instruction index, so C# can resume
  the function after handling an exit.
- Each instruction adds its cycles after it completes, as the block executor
  does, so machine time is exact at every exit.
- Memory accesses to RAM, the boot ROM and the flash window are direct, with the
  bounds of the chip's `UnspMemoryLayout` emitted as constants. Any other
  access exits before the instruction changes anything; pre-incremented pointers
  are computed into temporaries and committed only once the access is known to
  be direct.
- Calls, gotos and returns follow the block's own prediction: a return checks
  the popped address and exits when it differs. A reti ends its block and runs
  in C#.

### Running a compiled block

```mermaid
flowchart TD
    loop["Run loop: events, interrupts, budget"] --> choose{"Block compiled?"}
    choose -- no --> execute["ExecuteBlock: interpreted"]
    choose -- yes --> enter["RunCompiledBlock: stalls, pins, context slots"]
    enter --> generated["Generated function"]
    generated -- "exit: access it cannot do" --> one["C# runs that instruction"]
    one -- "nothing for the run loop to do" --> generated
    one -- "edge, interrupt or budget" --> settle
    generated -- "chain: next block compiled, fits the budget" --> next["Backend call loop runs the next block"]
    next --> generated
    generated -- "block ends, no chain" --> settle["Settle the block end as ExecuteBlock does"]
    execute --> loop
    settle --> loop
```

`RunCompiledBlock` mirrors `ExecuteBlock`. It computes the entry stalls, pins the
CPU state, RAM and flash for the call, fills the per-call slots of the context
block and calls the function. On an exit it runs the instruction with
`ExecuteBlockInstruction`, applies the executor's checks after a bus access
(budget, interrupts, clock change, stop) and calls the function again at the
next index. The end of the block is settled exactly as the executor does it.

A taken jump back to the block's start runs the block again inside the call when
the run loop would do nothing in between: no pending interrupt, clock change or
stop, the next run fits the cycle budget, and loop observation is off or muted
for long enough.

### Chaining

Each CPU keeps a chain table: its compiled blocks by start address, with each
block's number, maximum cycles and the stall masks of its first two
instructions. Where a block ends at a known next address, generated code chains
when C# allowed it for the call, the next block is in the table and its maximum
cycles fit before the event budget: exactly the run loop's conditions for
starting it. A backward branch chains only when the run loop would not report
it (loop observation off, or the target muted). Chaining adds the taken
branch's cycles, counts the block's instructions, computes the next block's
entry stalls from the hazards the block leaves, and returns the next function
negated; the backend's call loop runs it. On a title screen, chaining cut entries
from C# from 23 million to 2.4 million per 8 emulated seconds.

Where a window shows banks of a larger memory, the same address holds other code
in each bank. A bank with compiled blocks of its own has its own chain table,
which also lists the blocks outside the window; selecting a bank selects its
table together with its decoded blocks.

Blocks that cache stable registers are not chain targets: C# fills their cache
per call for the block it enters. A resting block (see the review) stays in the
table: taking it out was measured slower, up to a third on some games, because
chained runs cost no entry.

### Register accesses without exits

`CpuBus.CompiledAccess` classifies each register from its declarations
(`RegisterTiming`, handlers, `MapQueuedWrite`):

| Class | Declared property | Compiled handling |
| --- | --- | --- |
| Stable read | No `ReadsCurrentTime`: no side effects, the value changes only at edges or register writes | C# evaluates it with `PeekStable` before each call into a cache slot; a call never crosses an edge. Registers the block also stores are not cached. |
| Plain read | A stable read without a handler | Loaded from the bus's register memory, so it is current after a store in the same call and needs no cache slot. |
| Zero while idle | The sound channel status: channels stop by themselves, but only a register write starts one | Reads zero without an exit while no channel plays (`CpuBus.IdleReadsZero`, a stored value because every entry reads it, set by the sound processor whenever its status changes); exits otherwise. |
| Plain store | No handler and no write timing | Stored directly into the bus's register memory. |
| Queued write | A handler declared with `MapQueuedWrite`: its effect depends only on the old and new value and a captured register, and changes nothing the CPU can read | Stored directly and (address, old value, value, captured word) appended to a queue, which C# hands to the bus as soon as the call returns; the handler takes runs of writes as a span. The interpreter calls the same handler with one entry. A full queue exits. |

The I80 LCD strobe is the queued write in use. While diagnostics or the loop
recorder observe the bus, every register access exits, so they see each one.

### The review

After 256 compiled runs a block's exits and runs are weighed against the
instructions its generated code ran: an exit or a run costs about the saving on
six compiled instructions. A block above that is interpreted for 4096 runs,
twice as long after each further failure, and then reviewed again. Hot loops
stay compiled; short blocks and blocks that keep reaching untranslated
instructions mostly run in the executor. Only runs C# enters count: a block
reached by chaining pays no entry cost.

## Backends

### WebAssembly

`WasmBlockCompiler` writes one module per block, exporting the function.
`BrowserBlockCompiler` instantiates it against the .NET runtime's memory and
adds the function to the runtime's function table, which `compiled_code.c`
calls in a loop until a function returns an exit. The function table and memory
are internal to the .NET WebAssembly runtime (Mono's jiterpreter uses them);
`compiled-code.js` reaches them by wrapping `WebAssembly.instantiate` before the
runtime starts. `BrowserBlockCompiler.Create` self-tests the compiler and
returns null if anything fails, so an SDK change makes the emulator slower,
never wrong.

### IL

`ILBlockCompiler` emits each block as a static method of its own type in a
collectible dynamic assembly and calls it through a function pointer. Blocks are
grouped 256 to an assembly, so released code unloads with its group. A
compilation costs far more than in WebAssembly, so IL compiles after 1024 runs.

The apps compile beside the emulation (`BlockCompiler.Begin`, `BlockCompilation`):
one thread translates the waiting blocks and has the JIT compile them fully
optimized, and the CPU interprets each until it is ready. The emulation thread
installs the function, so handles and the chain table stay its own, and a block
discarded meanwhile is never installed. When a block starts to run compiled
then depends on the host's speed; both ways of running it give the same result.
The checks and benchmarks compile on the emulation thread instead, so that their
runs repeat. There the methods take part in tiered compilation: the first call
compiles quickly and the JIT optimizes the blocks that keep running.

On a low-end phone (Kirin 710F) at 30 frames per second, with the runtime warm:

| Scene | Late frames, emulation thread | Late frames, beside it |
| --- | --- | --- |
| Animated scene that brings in 700 blocks | 102 of 270, worst 263 ms | 10 of 270, worst 47 ms |
| Puzzle game | 17 of 180, worst 207 ms | 4 of 180, worst 37 ms |

`Create` returns null unless `RuntimeFeature.IsDynamicCodeCompiled`, so
it is unavailable under Native AOT and in WebAssembly.

Desktop JIT, 8 emulated seconds of each gameplay scenario from a fresh machine
(every run pays for its compilations):

| Scenario | Interpreted | IL |
| --- | --- | --- |
| Puzzle game (LCD) | 2290 ms | 1033 ms |
| Pet game | 928 ms | 919 ms |
| Platform game | 768 ms | 756 ms |
| Travel quiz | 610 ms | 608 ms |

Games whose time goes to the CPU gain over 2x; the others are bound by the C#
around blocks (entries, exits, events), as in WebAssembly.

The desktop app is built both for the JIT, with this backend, and as Native AOT,
which interprets. Over the 17 scenarios of `scenarios/benchmarks` (the last 8
emulated seconds, code already warm, fastest of three runs) the JIT build is
faster in every one: 1.1 to 2.7 times, 1.4 on average. The slowest scenario
still takes Native AOT 4.9 s for 8 emulated seconds on a desktop processor.

## Verification

- `CompiledExecutionTests` (Core) cover the C# side with a compiler whose
  functions exit at once, so every instruction runs through the exit handling.
- `ILCompilationTests` run the regression and random programs against the IL
  backend in the desktop tests.
- `tool/GeneralPlus.CompilationCheck` (WebAssembly under Node.js) and
  `tool/GeneralPlus.CompilationCheck.IL` (desktop JIT) run the same checks:
  regression programs for cases found in review, 40 random programs from
  hostile register values compared with interpreted and single-stepped
  execution (registers at every marker write, machines every frame), and with
  `verify GAME [--save SAVE]` a game compiled and interpreted side by side,
  compared after every frame. Every program must compile code.
- `scripts/check-compiled.ps1` (`verify.ps1 -CompiledCode`) runs both backends,
  with `-RomDirectory` on every game. Run it after any change to the translator
  or compiled execution.

## Limitations and next steps

- About half the time of a chained title screen is still in C#: entries into
  compiled code and the peripherals. Blocks that may not fit before the next
  event edge run in the block executor (`UnspCpu.EventEdgeBlocks.cs`), as
  generated code cannot stop mid-block at an edge. Each chain step stores and
  reloads the registers and context; cheaper steps or larger compiled regions
  are the next gains.
- Blocks that cache stable registers are not chain targets.
- Chaining paths for a one-instruction block ending without a branch, or a
  block starting with a flushing instruction, do not occur in the verified
  games; they follow the CPU's formulas but no check exercises them.
- FR reads and pops of SP have no translation: no verified game reaches them in
  compiled code.
- IL code is released per assembly of 256 blocks; memory over long sessions
  with much invalidation is not yet measured.
- The WebAssembly integration depends on internals of the .NET WebAssembly
  runtime; the self-test turns a break into a fallback, not an error.
