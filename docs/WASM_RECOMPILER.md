# WebAssembly recompiler and queued register writes (design)

Status: design, not implemented. The browser build interprets the u'nSP CPU with
decoded blocks. This document describes how hot guest code would instead run as
WebAssembly generated at run time, and how register accesses avoid leaving that
code. Desktop JIT and Native AOT keep the interpreter.

## Why

Measured on a phone (Snapdragon 695, Chrome), a display-bound game runs at about
half speed: gameplay frames take 65 ms against a 33 ms budget (79 ms while the
phone caps its fast cores without touch input). The emulation worker is
saturated, never collects garbage, and spends 97% of its time in the emulator
core; the frontend is not involved.

Under WebAssembly (Node.js, `scripts/compare-runtimes.ps1`) that workload spends
about 69% of its time interpreting CPU instructions, 16.5% in the register
access path and the rest in timers, interrupts and rendering. Nearly all of it is
two loops: one streams pixels to the I80 LCD with three register accesses per
pixel (53% of executed instructions), the other copies memory (41.5%).

Feasibility experiments (outside the repository) established:

| Question | Result |
| --- | --- |
| Can AOT-compiled C# call generated WebAssembly without JavaScript? | Yes, through the runtime's function table: 11 ns per call via a small C helper with `SuppressGCTransition` (40-58 ns through a C# unmanaged function pointer; a normal call is 5 ns) |
| Can generated code use the CPU state and memory in place? | Yes: unmanaged and pinned memory, across garbage collections |
| Calling back into C# from generated code | 82 ns per call; generated code must return instead |
| Gain with both loops compiled by hand, register accesses still going through the bus | 1.65x (2902 to 1764 ms per 4 emulated seconds), exact |

The last row shows the limit of compiling the CPU alone: with an exit for every
register access the estimate falls to about 1.4x, while real time on the phone
needs about 2x and a comfortable margin 2.4x. The design therefore also keeps
register accesses inside compiled code wherever the existing register
declarations prove it exact.

## Principles

- Exact: compiled execution must leave the same machine state, audio and time as
  instruction-by-instruction execution. The interpreter stays the reference.
- One implementation of every instruction's meaning in the translator, and one of
  every peripheral's behaviour in C#. No game-specific code, no addresses or
  instruction patterns of particular firmware.
- Generated code never calls managed code. It returns to C# with an exit reason.
- Anything not supported falls back to the block interpreter, per block.
- The browser integration is optional: a startup self-test decides whether
  compiled execution is used at all.
- Simple translation first: guest registers in WebAssembly locals, constant
  register indices, direct memory access, native control flow, precomputed cycle
  costs. No SSA, register allocation or optimization passes unless measurements
  demand them.

## Components

| Component | Location | Role |
| --- | --- | --- |
| WebAssembly writer | `src/GeneralPlus.Core/Cpu/Compilation/` | Encodes modules: types, imports, functions, instructions. Knows nothing about the emulator. |
| Block translator | `src/GeneralPlus.Core/Cpu/Compilation/` (part of `UnspCpu`) | Translates a decoded block into one function, reusing the decoder's instruction forms, cycle costs and pipeline stalls. Needs the CPU's internal types, so it lives in Core. |
| Compiled-code host | interface in Core, implementation in `src/GeneralPlus.Web/` | Installs a module and returns something callable; runs it. Absent on desktop. |
| Browser host | `src/GeneralPlus.Web/` | JavaScript instantiates modules against the runtime's memory and adds their functions to its function table; a C helper linked into the runtime (`NativeFileReference`) makes the call. |

### Runtime integration risk

The runtime's function table and memory are internal to the .NET WebAssembly
runtime (`getWasmIndirectFunctionTable`, `getMemory`); Mono's own jiterpreter uses
them, but they are not public API. The experiments reached them by wrapping
`WebAssembly.instantiate`. The browser host isolates this dependency, runs a
self-test at startup (install a function, call it, check its result and a memory
round trip), and disables compiled execution if anything fails. An SDK update can
then make the emulator slower, never wrong.

`SuppressGCTransition` is valid because generated code neither allocates nor
calls managed code, and every call is bounded: compiled execution stops at the
next peripheral edge at the latest.

## State and memory

Generated code addresses guest state by fixed offsets:

- CPU state: the `CpuState` struct held inline in `UnspCpu`, pinned for the
  duration of a compiled call (the CPU object does not move while generated code
  runs).
- RAM, the boot ROM and the flash image: pinned arrays (or pinned-heap
  allocations), passed as base addresses.
- Machine time: `PendingCycles` and `EventCycleBudget` are mirrored into a small
  pinned context block for the call and written back on return.

## Compiled execution

A compiled function corresponds to a decoded block: the same boundaries, the same
per-instruction cycles including stalls, the same rule that a block runs only when
`PendingCycles + MaximumCycles < EventCycleBudget` and no interrupt is acceptable.
It returns one of:

| Exit | Meaning | C# then |
| --- | --- | --- |
| End of block | Taken jump or fall-through; next program counter | Run-loop bookkeeping as after `ExecuteBlock`, then the next block |
| Register access | The instruction index, address and value | Performs the access on the bus with the executor's exact timing and break checks, then resumes |
| Unsupported | An instruction form the translator does not handle | The interpreter runs the rest of the block |

Version 1 returns at every block end, as the interpreter does, so loop
observation, muting and fast-forward behave unchanged. A later version may keep
loops inside generated code when the bounds that make it exact can be computed in
advance (cycle budget, loop-observation muting, no pending interrupt), as the
feasibility experiment did by hand.

Compiled code is invalidated exactly where decoded blocks are: flash writes to
sectors holding decoded code, configuration changes, resets and checkpoint loads.

## Register accesses without exits

Register declarations (`RegisterTiming`, the edge-stable and time-independent
tables in `Gpl951xx.Registers.cs`) already state what an access depends on. The
translator uses them as follows; everything else exits.

| Access | Declared property | Compiled handling |
| --- | --- | --- |
| Read of an edge-stable register | No side effects; contents change only at edges or register writes | The first read in a compiled call exits; C# evaluates the register and stores the value in a per-call cache. Later reads in the same call use the cache. The call ends before the next edge, and any register write that could change the value exits or clears the cache. |
| Write of a time-independent register without a handler | Stores the value; nothing else | Direct store into the bus's register memory. |
| Write of a register with a declared queued effect | The handler only changes peripheral state that the CPU cannot read and that affects no timing | Appended to a queue in the context block, with the values the handler needs captured at write time. |
| Any other access, or any access while diagnostics or loop recording observe the bus | — | Exit. |

### Queued effects

A peripheral may declare a register write as queued when its effect is confined
to state that nothing reads until a defined point. The first user is the I80 LCD:
the strobe at `0x7050` commits the data latch at `0x705b` as a command or a pixel.
The LCD controller's state is read only when a frame is rendered, a checkpoint is
written or a diagnostic inspects it; the CPU's status register `0x705a` depends on
display timing, not on controller state.

This is bounded, synchronous batching, not a second synchronization mechanism:
the queue never outlives one compiled call, a call never crosses a peripheral
edge, and the queue is empty whenever C# runs anything else (event processing,
interrupts, DMA, rendering, checkpoints, diagnostics).

The queue entry holds the control value and the latch value captured at the
strobe, so the deferred effect is exactly the immediate one. C# applies queued
entries, in order, through the same method the interpreter calls, whenever a
compiled call returns. Nothing can observe the controller between a write and
that point, so ordering against other peripherals is preserved. The interpreter
keeps applying the effect immediately.

The declaration lives with the peripheral's register mapping, next to its
handler, and names the captured registers, so the translator needs no knowledge
of the LCD.

## Verification

- The existing `--step-check`, randomized block differential tests and bit-exact
  ROM traces run with compiled execution enabled (under Node.js for WebAssembly).
- A translator test per instruction form: random operands and state, one
  instruction compiled against the interpreter.
- Queued effects: tests that render, checkpoint and inspect the LCD in the middle
  of streamed writes.
- Speed: `scripts/compare-runtimes.ps1` and measurements on the phone, against the
  targets below.

## Phases and decisions

| Phase | Content | Decision after |
| --- | --- | --- |
| 1 | WebAssembly writer, browser host with self-test and fallback, translation of the instruction forms of the measured hot loops, exits for every register access | Generated code within reach of the hand-specialized experiment (about 1.6x for the measured loops without exit costs); gains measured on several games, not only the display-bound one; the remaining register-access cost measured before phase 2 is designed in detail |
| 2 | Edge-stable read cache, direct stores, queued LCD effects | 2x on the phone for the display-bound workload (target 2.4x) |
| 3 | Remaining instruction forms by profile; loops kept inside generated code where exact | Coverage and gains on other games |

If phase 1 generated code is far slower than the hand-specialized experiment, or
the runtime integration proves unworkable, the project stops and the interpreter
remains the only engine.

## Open questions

- Whether pinning the CPU object for each call costs measurably, or the state
  should move to unmanaged memory.
- Compilation latency and memory: compile a block after it has run a number of
  times, and bound the number of installed modules.
- How the queue size and the edge-stable cache interact with long compiled runs
  once loops stay inside generated code.
