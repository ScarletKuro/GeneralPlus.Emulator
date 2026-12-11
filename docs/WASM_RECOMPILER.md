# WebAssembly recompiler

The browser build runs frequently executed guest code as WebAssembly generated
at run time, and keeps register accesses inside that code wherever the register
declarations prove it exact. Desktop JIT and Native AOT interpret as before: the
compiled path exists only where a block compiler is set, which only the
browser worker does. Players can turn it off under Options, Emulation ("Compile game code"), also while a game runs; the option is grayed out where the browser cannot run generated code.

Status: compilation of the common ALU, memory, jump, control-transfer and
shifted forms, register accesses without exits, and loops kept inside generated
code, and chaining from one compiled block into the next are implemented (see
[Limitations](#limitations-and-next-steps)).

## Why

A display-bound game ran at half speed on a phone (Snapdragon 695, Chrome):
gameplay frames took 65 ms against a 33 ms budget, 79 ms while the phone capped
its fast cores without touch input. Profiling on the device showed the emulation
worker saturated, never collecting garbage, and spending 97% of its time in the
emulator core: the frontend, the worker and rendering were not the problem.

Under WebAssembly the workload spent about 69% of its time interpreting CPU
instructions and 16.5% in the register access path. Interpreter tuning had
already been taken far (decoded blocks, loop fast-forward, inline CPU state);
nothing left in it could give the 2x the phone needed.

## Decisions and the alternatives measured

Every choice below was made after a prototype or measurement; the numbers are
from Node.js unless noted.

| Question | Chosen | Rejected, and why |
| --- | --- | --- |
| How C# calls generated code | A small C function linked into the runtime (`compiled_code.c`, `NativeFileReference`) calls the function-table entry; C# reaches it with `[DllImport]` and `[SuppressGCTransition]`: 11 ns per call | A C# `delegate* unmanaged` to the table index: 40-58 ns, Mono's unmanaged-call path. A JavaScript call: 76 ns. A plain C# call costs 5 ns for comparison. |
| How generated code reaches C# for an access it cannot do | It returns an exit reason; C# runs that one instruction and calls the code again: about 11 ns each way | Calling an `[UnmanagedCallersOnly]` C# method from generated code: 82 ns per call, and incompatible with `SuppressGCTransition`. |
| What to compile | Decoded blocks, the units the interpreter already uses, with an entry at every instruction | Whole traces or functions: more machinery, and blocks already carry exact cycle and pipeline data. |
| Loops | A block's own taken jump back to its start runs the block again inside the call, within bounds C# computes | Returning at every iteration: one call per loop pass made compiled code slower than the interpreter on short loops. |
| Register accesses | Classified from the existing register declarations; stable reads cached per call, plain stores direct, LCD strobes batched within the call | Exiting at every access: a hand-specialized version of the hot loops reached only 1.65x with exits free, about 1.4x with their cost, because one loop makes three register accesses per pixel. Calling peripheral handlers directly from generated code: see the 82 ns above. |
| Batched writes | Applied by C# as soon as the call returns, before anything else runs | A queue that persists across calls or edges: it would need flushing before interrupts, events, DMA, rendering and checkpoints, a second synchronization mechanism next to the scheduler. |
| Optimizing the I/O path instead | Not as a solution | With the CPU still interpreted the I/O path is 16.5% of the time; delegates replaced by function pointers in the hottest handlers changed nothing measurable. |
| Where the translator lives | Its own project, `GeneralPlus.Compilation`, referencing Core through a small public contract (`BlockCompiler`, `BlockInstruction`, `UnspArchitecture`, `CompiledContext`, `CompiledExit`); it writes through an abstract stack-machine emitter (`CodeEmitter`) that each backend implements | In Core beside the decoder: nothing would stop Core code from coming to depend on a code format. `InternalsVisibleTo` from Core: the boundary would hold only by convention. A translator per backend: the instruction semantics would exist twice and drift apart, which is how width and status-register bugs entered new execution paths before. |
| Desktop and Android | IL (`GeneralPlus.Compilation.IL`) where code is JIT-compiled; Native AOT interprets | WebAssembly AOT and Native AOT cannot run emitted IL. On a low-end Android phone, CoreCLR interprets a puzzle game at 64% speed, where the same game needs compiled code; see [The IL backend](#the-il-backend). |
| Between blocks | Chaining: at the end of a block, generated code looks the next address up in the CPU's chain table and, where the run loop would only start that block, sets the context up for it and returns its function negated; the C helper calls it | Returning to C# after every block: a title screen made 58 million block runs per 8 emulated seconds, the interpreted ones averaging 3.6 instructions, and paid the entry cost on each. Links per exit site: every release would have to find and undo the links into a block, where a table slot is simply cleared. WebAssembly tail calls: not measured; the C loop needs no newer WebAssembly feature. |
| Blocks that gain nothing | Reviewed after 256 compiled runs and interpreted for a while when exits and entry costs outweigh the compiled instructions, then reviewed again | Compiling every eligible block: a title screen with calls and pushes in its hot blocks ran 33% slower compiled. Rejecting for good: loop lengths change between startup and play, so an early verdict can remove the speedup. |

The hand-specialized experiment (both hot loops written in C# with the
executor's exact semantics) also served as the target for generated code: Mono
compiles C# through LLVM, so it shows what straightforward translation should
reach.

## How it works

### Components

| Component | Location | Role |
| --- | --- | --- |
| Compiler contract | `src/GeneralPlus.Core/Cpu/Compilation/` (`BlockCompiler`, `BlockInstruction`, `UnspArchitecture`, `CompiledContext`, `CompiledExit`) | What Core gives a block compiler and expects from generated code; no code format. |
| Translator | `src/GeneralPlus.Compilation/` (`BlockTranslator`, `CodeEmitter`, `StackOp`, `CodeType`) | Turns a decoded block into one function, written through a backend's emitter. |
| WebAssembly writer | `src/GeneralPlus.Compilation.Wasm/` (`WasmModuleBuilder`, `WasmCode`) | Encodes modules; `WasmCode` is the WebAssembly emitter. |
| WebAssembly compiler | `WasmBlockCompiler` (`GeneralPlus.Compilation.Wasm`), `BrowserBlockCompiler` (Web) | Translates and installs a block and runs its function; the browser class supplies installing and running. Absent on desktop. |
| Browser integration | `src/GeneralPlus.Web/wwwroot/js/compiled-code.js`, `Compilation/compiled_code.c` | Instantiates modules against the runtime's memory and adds their function to its function table; the C helper calls it. |
| IL compiler | `src/GeneralPlus.Compilation.IL/` (`ILBlockCompiler`, `ILCode`) | Emits each block as IL for the JIT; desktop and Android CoreCLR only. |
| Compiled execution | `UnspCpu.Compilation.cs` | Compiles blocks, runs them with the block executor's semantics, handles exits, queued writes and the review. |
| Register classification | `CpuBus` virtual members, `MemoryBus.Compilation.cs`, `RegisterMap.MapQueuedWrite` | What compiled code may do with each register. |

The runtime's function table and memory are internal to the .NET WebAssembly
runtime (Mono's jiterpreter uses them; they are not public API).
`compiled-code.js` reaches them by wrapping `WebAssembly.instantiate` before the
runtime starts. `BrowserBlockCompiler.Create` self-tests the compiler (a function that
reads and writes memory and returns a value) and returns null if anything fails,
so an SDK change makes the emulator slower, never wrong.

### Compilation

A block is compiled after the backend's `CompileThreshold` runs (64 for
WebAssembly, 1024 for IL) when it starts with at least three
translatable instructions; blocks continue past their loops' jumps, so an
untranslated instruction late in a block is often never reached and becomes an
exit there. The module exports one function taking the address of a context
block (`CompiledContext`) and returning an exit code
(`CompiledExit`). Compiled code is dropped with its decoded block, so it
is invalidated exactly where decoded blocks are (flash writes to sectors holding
decoded code, configuration changes, resets, checkpoint loads). Its function is
released then (`BlockCompiler.Release`) and the table slot reused, also when
a block is evicted from the block cache or the CPU's compiler is cleared, which the
browser worker does when another game or save replaces the session. Each CPU
owns its context block and queue, pinned for its lifetime like its chain table
and muted-loop tables, so their addresses are written into the context once.

### Translation

- Guest registers live in WebAssembly locals, loaded on entry and stored once at
  the end; registers stay 16 bits wide, as in the interpreter: a data-segment
  step wraps DS within SR, and operands are read as 16 bits.
- Flags follow the interpreter's formulas; a conditional jump tests the
  interpreter's own condition table, folded into a 16-bit constant per jump.
- A `br_table` at the start enters at any instruction index, so C# can resume
  the function after handling an exit.
- Each instruction adds its cycles after it completes, as the block executor
  does, so machine time is exact at every exit. The first two instructions' entry
  stalls come from the context block.
- Memory accesses to RAM, the boot ROM and the flash window are direct. Any other
  access exits before the instruction changes anything; pre-incremented pointers
  are computed into temporaries and committed only once the access is known to be
  direct.
- Instruction addresses follow the calls, gotos and predicted returns the block
  followed.

Translated forms: ALU with register, 6- and 16-bit immediate, direct, BP-offset
and indirect operands (with post- and pre-increment and the data segment), the
extended-register immediate form, data-segment moves, conditional jumps, pushes
and pops (except those popping SP), calls, gotos, returns, ALU operations on
a shifted or rotated register, the multiplies (R4:R3 = rA * rB, signed,
unsigned by signed or unsigned), the extended register forms on R0-R15, the
extended Ra = Rb op imm16 form and extended pushes and pops of R8-R15. Stack accesses outside direct RAM exit. A reti ends its
block and runs in C#, which settles its nested cycle and the interrupt sample
it defers. A call or goto sets PC and SR's code segment as the
interpreter does, clearing SR bits above 15. A return the block predicted checks
the popped address and exits when it differs; an unpredicted return ends the
block. Shifted operations read and write the shift buffer of the current
interrupt level through an address C# sets before each call.

### Running a compiled block

`RunCompiledBlock` mirrors `ExecuteBlock`. It computes the entry stalls, pins the
CPU state, RAM and flash for the call (the state lives in the CPU object, RAM
and flash belong to the bus), fills the per-call slots of the context block
and calls the function. On an exit it runs the instruction with `ExecuteBlockInstruction`,
applies the executor's checks after a bus access (budget, interrupts, clock
change, stop) and calls the function again at the next index. The end of the
block is settled exactly as the executor does it.

A taken jump back to the block's start runs the block again inside the call when
the run loop would do nothing in between: no pending interrupt, clock change or
stop, the next run fits the cycle budget, and loop observation is off or muted
for long enough. C# computes these bounds per call; the second and later
iterations use the entry stalls of an emptied pipeline.

### Chaining

Each CPU keeps a chain table (`ChainTable`): its compiled blocks by start
address, with each block's number, maximum cycles and the stall masks of its
first two instructions. Core enters a block when it compiles and clears the slot
before its function is released. Blocks that read stable registers are left out:
C# fills their cache per call for the block it enters.

Where a block ends at a known next address (a jump taken, the end of the block,
a return), generated code chains when C# allowed it for the call (no pending
interrupt, clock change or stop, blocks allowed), the next block is in the table
and its maximum cycles fit before the event budget, exactly the run loop's
conditions for starting it. A backward branch chains only when the run loop
would not report it: loop observation off, or the target muted after the
branch, which generated code checks in the CPU's muted-loop tables against the
instruction count. Chaining adds the taken branch's three cycles, counts the
block's instructions, computes the next block's entry stalls from the hazards
the block leaves (the CPU's formulas, with the masks from the table) and its own
loop bounds, records its number as the current block, and returns the next
function negated. `gp_compiled_run` calls functions until one returns an exit.

`RunCompiledBlock` follows the current block: exits are handled, the review
fed and the end settled for the block the call ended in, and the instruction
counts include the chained blocks. On the title screen that was compiled before
at 23 million entries per 8 emulated seconds, chaining leaves 2.4 million, and
95% of instructions run in generated code.

### Register accesses without exits

`CpuBus.CompiledAccess` classifies each register from its declarations
(`RegisterTiming`, handlers, `MapQueuedWrite`):

| Class | Declared property | Compiled handling |
| --- | --- | --- |
| Stable read | No `ReadsCurrentTime`: no side effects, the value changes only at edges or register writes | C# evaluates it with `PeekStable` before each call into a cache slot; a call never crosses an edge. Registers the block also stores are not cached. |
| Plain store | No handler and no write timing | Stored directly into the bus's register memory, which is the CPU's direct RAM array. |
| Queued write | A handler declared with `MapQueuedWrite`: its effect depends only on the old and new value and a captured register, and changes nothing the CPU can read | The word is stored directly and (address, old value, value, captured word) appended to a queue; C# hands the queue to the bus in one call as soon as the call returns, and the bus passes each run of consecutive writes to one register to its handler as a span (`QueuedWrite` entries, read in place), which applies them in order with the captured word as a parameter. The interpreter calls the same handler with one entry. A full queue exits. |

The I80 LCD strobe at `0x7050` is the queued write in use: it commits the data
latch at `0x705b` to the LCD controller, whose state only rendering, checkpoints
and diagnostics read. While diagnostics or the loop recorder observe the bus
(`CpuBus.Observed`), every register access exits, so they see each one.

### The review

After 256 compiled runs a block's exits and runs are weighed against the
instructions its generated code ran: an exit costs about the saving on six
compiled instructions and a run about the same. A block above that is
interpreted for 4096 runs, twice as long after each further failure, and then
reviewed again, since loop lengths and paths change as a game moves on. Hot
loops, which run thousands of compiled iterations per call, stay compiled;
short blocks and blocks that keep reaching untranslated instructions mostly run
in the executor. Blocks are marked not compilable only when their first
instructions have no translation. Only runs C# enters count: a block reached by
chaining pays no entry cost, and the instructions chained to from a block count
for it.
A resting block stays in the chain table, so other compiled blocks still chain
into it: taking it out during its rest was measured slower (up to a third on
some games), because chained runs cost no entry and most of its exits are
cheap compared with returning to C# at every run.

## Verification

Desktop tests cannot run generated code; `CompiledExecutionTests` in Core's tests (with no translator) cover the C#
side with a compiler whose functions exit at once, so every instruction runs through
the compiled path's exit handling, and check function release and the review.
`tool/GeneralPlus.CompilationCheck` runs generated code under Node.js with the
browser's compiler: `verify GAME` runs a compiled and an interpreted machine
side by side and compares machine time, audio and the full checkpoint after
every frame. `regressions` runs the same comparison on small boot-ROM programs
for cases found in review, and fails a program that compiles nothing or misses
its observation point; then 40 random programs from hostile register values
(0xffff, sign boundaries, DS wraps, MULS pointers) over the forms blocks hold,
comparing every register as stored at each marker write (odd seeds) and the
machines each frame; even seeds run unobserved so compiled register fast
paths are covered, and each program's first frame also runs single-stepped.
Each program must compile code, and observed ones must reach their marker. `scripts/check-compiled.ps1` publishes the tool once and
runs the regressions and, with `-RomDirectory`, every game image;
`scripts/verify.ps1 -CompiledCode` includes it. Run it after any change to the
translator or to compiled execution.

A frame-end checkpoint cannot see SR bits above 15: `EndExecution`
synchronizes PC and SR through the interpreter's mask, and loop recording can
synchronize them earlier. So programs about them read SR where a write exits
compiled code while the block stays compiled: observing the bus makes every
register write exit. "Status upper bits after register-mode forms" steps DS
over a wrap before each form and reads SR at a marker write right after it;
without the 16-bit mask on the generated DS step it fails at frame 12
(compiled `0x10000`, interpreted `0`). The segment-carry program reads SR at
a watchdog write inside a callee and covers calls after a DS step; it does not
catch that mutation, as the call itself clears the upper bits. The random
programs observe every register as stored at their marker writes for the same
reason.

Games are verified from independent boot, and from a gameplay save with
`verify GAME --save SAVE`; the desktop ROM traces and the
interpreter's own tests are unaffected by design and are checked as usual.

## The IL backend

`GeneralPlus.Compilation.IL` emits the same translation as IL, so the JIT
turns blocks into native code where code is JIT-compiled (desktop and Android
CoreCLR; `ILBlockCompiler.Create` returns null elsewhere, checked with
`RuntimeFeature.IsDynamicCodeCompiled`). The emitter maps the stack machine
onto IL's evaluation stack, structured blocks onto labels, and addresses onto
native integers: the context block's address slots are 8 bytes, of which
WebAssembly reads the low half.

Each block is a static method of its own type in a collectible dynamic
assembly, called through a function pointer. Such methods take part in tiered
compilation: the first call compiles quickly and the JIT optimizes blocks that
keep running on a background thread. A `DynamicMethod` is compiled fully
optimized on the emulation thread, measured at about 1.5 ms per block, and
blocks are grouped 256 to an assembly so released code can be unloaded with
its group. Because a compilation still costs far more than WebAssembly's, IL
compiles a block after 1024 runs rather than 64.

Measured on the desktop JIT, 8 emulated seconds of each gameplay scenario from
a fresh machine (so every run pays for its compilations):

| Scenario | Interpreted | IL compiled |
| --- | --- | --- |
| Puzzle game (LCD) | 2290 ms | 1033 ms |
| Pet game | 928 ms | 919 ms |
| Platform game | 768 ms | 756 ms |
| Travel quiz | 610 ms | 608 ms |

Games whose time goes to the CPU gain over 2x; the others are bound by the C#
around blocks (entries, exits, events), as in WebAssembly. Desktop tests run
the compilation check's regression and random programs against the IL
compiler (`ILCompilationTests`), and `tool/GeneralPlus.CompilationCheck.IL`
checks games as the WebAssembly check does.

## Results

| Display-bound game, 4 emulated seconds | Interpreted | Compiled |
| --- | --- | --- |
| Gameplay, Node.js | 2762 ms | 1180 ms (2.3x) |
| Title screen, Node.js | 2490 ms | 2526 ms (equal) |
| Gameplay on the phone (Chrome) | 12-15 fps | 29-33 fps, full speed |

Frames are exact against interpreted execution in every game verified.

## Limitations and next steps

- About half the time of a chained title screen is still in C#: entries into
  compiled code and the peripherals. Blocks that may not fit before the next
  event edge run in the block executor up to the edge
  (`UnspCpu.EventEdgeBlocks.cs`) instead of instruction by instruction; they are
  not compiled, as generated code cannot stop mid-block at an edge. Each chain
  step stores and reloads the registers and context; cheaper steps or larger
  compiled regions are the next gains in generated code.
- Under the desktop JIT, one game runs 4-5% slower with the event-edge executor
  active: the work it saves is real, but Dynamic PGO then optimizes the hot loop
  less well for that game (the difference disappears with `DOTNET_TieredPGO=0`).
  Native AOT and WebAssembly are unaffected; which JIT decision causes it is
  not yet known. Loop recording through decoded blocks
  (`UnspCpu.RecordingBlocks.cs`) does the same to another game, 9-36% slower
  under the desktop JIT though it records little, and also neutral without
  Dynamic PGO.
- Blocks that read stable registers are not chain targets.
- Chaining paths for a one-instruction block ending without a branch, or a
  block starting with a flushing instruction, do not occur in the verified
  games; they follow the CPU's formulas but no check exercises them. (A
  multiplier result read across blocks has its own regression program.)
- FR reads and pops of SP have no translation: no verified game reaches them
  in compiled code.
- The runtime integration depends on internals of the .NET WebAssembly runtime;
  the self-test turns a break into a fallback, not an error.
