# Guest debugger

Inspects and steps the emulated u'nSP CPU, using the machine scheduler so timers,
interrupts, audio and frame boundaries continue to work. A session stays open
between commands. The source ROM and optional save are read only.

```powershell
dotnet run --project tool/GeneralPlus.Debug -c Release -- --rom D:\Games\game.bin
```

Add `--boot BIOS`, `--save SAVE`, `--profile ID` or `--profiles DIR` as needed.
`--commands FILE` reads a batch instead of standard input. No vendor images are
required for the debugger's synthetic tests.

Enter text commands or JSON objects, one per line. All responses are JSONL with
`version: 1`, the request's optional `id`, `ok`, and either `result` or `error`.
There are no prompts or banners on standard output.

```text
state
disasm 0x9040 16
backtrace
break 0x9050
run 100000
step 1
watch 0x1726 2 w
memory 0x1726 8
input button.B 1
run 100000
input button.B 0
peripherals
capture D:\Debug\screen.png
save D:\Debug\new-session.sav
quit
```

The same commands in structured form:

```json
{"id":"next","command":"step","count":1}
{"id":"code","command":"disasm","address":"0x9040","count":16}
{"id":"watch","command":"watch","address":"0x1726","count":2,"access":"rw"}
{"id":"continue","command":"run","count":100000}
{"id":"button","command":"input","action":"button.B","value":1}
```

- Addresses are **word addresses**; use `0x` for hexadecimal. Memory and disassembly
  commands accept at most 4,096 words/instructions per response.
- `run` and `step` accept 1–10,000,000 scheduler steps; the default is 1. Sleeping
  steps advance peripheral time without executing a CPU instruction.
- Breakpoints stop **before** the instruction, including the current PC. Use
  `step 1` to leave a breakpoint. `unbreak ADDRESS` removes one; `clear` removes
  all breakpoints and watchpoints.
- Watchpoints stop **after** the accessing instruction. `r` includes instruction
  fetches; `w` includes writes even when the value stays the same. These are CPU
  accesses, including interrupt stack/vector accesses, not DMA or renderer accesses.
  `unwatch ADDRESS` removes watchpoints starting at that address.
- Stops include a bounded history of the latest 64 decoded instructions and a `callStack`:
  the return addresses of the calls in progress, innermost first. `backtrace` reports the same
  for the current position. The session tracks the calls it steps, so the list is exact but
  starts at the first call stepped: calls already in progress when it started are not known.
- `state` includes CPU registers, flags, interrupt contexts, division progress,
  RTC ticks and input levels. `peripherals` and `memory` inspect banked memory and
  register **shadows** without consuming FIFOs, reading the RNG or advancing time.
  Shadows can differ from a live peripheral read.
- `input` accepts the [shared device actions](../../docs/DEVELOPMENT_TOOLS.md).
- Captures and exported saves require a new filename; existing files are preserved.
- A guest execution error leaves the session available for inspection, but further
  execution requires a fresh debugger process. Command errors return `ok: false`;
  the process exits 1 if any command failed, otherwise 0.

Debug stepping prioritizes observation over speed. It disables CPU direct memory
access while observing it. Normal emulation keeps its optimized execution paths.
The disassembler is a managed adaptation of the retained MAME reference. Maintain
the C# source directly; the optional `scripts/verify-disassembler.cjs` compares it
with the standalone native reference.
