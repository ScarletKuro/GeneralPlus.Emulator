# Guest debugger

Inspects and steps the emulated u'nSP CPU, using the machine scheduler so timers,
interrupts, audio and frame boundaries continue to work. A session stays open
between commands. The source ROM and optional save are read only.

```powershell
dotnet run --project tool/GeneralPlus.Debug -c Release -- --rom D:\Games\game.bin
```

Add `--boot BIOS`, `--save SAVE`, `--profile ID`, `--profiles DIR` or
`--labels FILE` as needed. Without `--profile`, a ROM that no profile lists runs
on the default board for its chip, with a warning. `--commands FILE` reads a batch instead of standard
input. No vendor images are required for the debugger's synthetic tests.

GPL951xx and GPL162xx games work alike; the few differences are noted below.

Commands are text, one per line; `#` starts a comment. Each command is echoed as
`> command`, followed by its result as compact text. A failed command prints
`error: ...`, and the process then exits 1, otherwise 0. Piping a whole batch in
and reading the transcript is the intended use:

```text
play D:\Debug\walk-right.txt
label 0x1901 player_x horizontal position in pixels
watch player_x 2
hits 4
watch player_x 1 w =0xa2
frames 30
disasm 0x19d60 24
break 0x19d71
run 1000000
memory 0x1900 8
capture D:\Debug\screen.png
save D:\Debug\new-session.sav
quit
```

```text
> hits 4
hits 4 of 4 (count) in 3103557 steps
frame 10124  write [001901 player_x] = 00a0 by 019d71  calls 019e51 read_input+0x48 < 011425 < 010f73
frame 10124  write [001901 player_x] = 00a1 by 019d71  calls 019e51 read_input+0x48 < 011425 < 010f73
...
```

- Addresses are **word addresses** printed in hexadecimal; on input use `0x` for
  hexadecimal, or a label name. `memory ADDRESS [WORDS]` and `disasm [ADDRESS] [COUNT]`
  (default: the PC and 16 instructions) accept at most 4,096 words or instructions.
- `play SCRIPT` plays a [Replay](../GeneralPlus.Replay/README.md) text script or
  JSON scenario from the current state, frame by frame as `frames` runs them: at
  full speed when nothing is set to stop at. A breakpoint, watchpoint or interrupt stops it
  part-way, reporting the frames played; playing again starts from the script's
  first frame. The scenario's initial save, profile and assertions are not used.
- Numbers (addresses, counts, steps) are decimal or `0x` hexadecimal, so
  `watch 0x40000 0x3c0000 r` watches every flash word above the code area.
- `step N` and `run N` accept 1–10,000,000 scheduler steps; the default is 1. Sleeping
  steps advance peripheral time without executing a CPU instruction. `step` ignores
  breakpoints.
- `frames N` (1–1,000) runs to the frame boundary N frames ahead. With no breakpoint,
  watchpoint or interrupt stop set it runs at full emulation speed; the calls made meanwhile are
  then unknown, so the call stack and instruction history start afresh. Otherwise it
  steps and stops at the first of them.
- `hits N [STEPS]` steps until the watchpoints have been hit N times (1–10,000),
  printing each hit's frame, access, writer and call stack. It ends early at a
  breakpoint, at an interrupt stop or after STEPS scheduler steps (default 10,000,000). N is a count, not an
  address. To count how often code runs, or find who calls it, watch the code address
  with reads (`watch ADDR 1 r`, since reads include instruction fetches) and use
  `hits`; `break ADDR` stops only once per command.
- `profile [FRAMES]` (1–600, default 60) steps that many frames and lists the busiest
  64-word code regions and instruction addresses, by share of instructions executed,
  and the most accessed hardware registers per frame. Stepping executes every
  instruction, so loops that fast-forward when running count in full: it shows the
  work the guest does. Breakpoints, watchpoints and interrupt stops end it early.
- `trace [STEPS]` (1–10,000, default 100) steps and prints each instruction executed
  with its data accesses, as `R[address]=value` and `W[address]=value`, leaving out the
  fetches of its own words; words moved by DMA are not listed. Breakpoints, watchpoints and
  interrupt stops end it early.
- Breakpoints stop **before** the instruction, including the current PC. Use
  `step 1` to leave a breakpoint. `unbreak ADDRESS` removes one; `clear` removes
  all breakpoints, watchpoints and interrupt stops.
- `watch ADDRESS [WORDS] [r|w|rw] [=VALUE]` stops **after** the accessing
  instruction; with `=VALUE`, only at an access that reads or writes that value.
  `r` includes instruction fetches; `w` includes writes even when the value stays
  the same. CPU accesses, including interrupt stack/vector accesses, and DMA count; what
  the renderer and the sound channels read does not. `unwatch ADDRESS` removes
  watchpoints starting there.
- A DMA access names the channel (or the copy into sprite RAM), the other end of the
  transfer and the instruction that started it:
  `write [7410] = 0123 by DMA channel 0 from [030010], started by 01a2c4`. One
  that packs or splits words shows at each end the value really read or written there. A transfer
  finishes within that instruction, so a stop reports the first word that hit, and
  `hits` counts it once. A device that takes its words one at a time, such as an audio
  output, paces the transfer; whatever the CPU executes then is unrelated and not named.
- `interrupt fiq`, `interrupt irq0` … `irq7` or `interrupt any` stops when the CPU enters
  that interrupt, before its handler's first instruction; the last instruction listed is
  the one it interrupted. Several can be set; `interrupt` lists them and `interrupt off`
  removes them.
- `label ADDRESS NAME [note]` names an address, `unlabel ADDRESS` removes the name
  and `labels` lists them. Code addresses (PCs, callers, breakpoints) show the
  nearest label at most 0x1000 words before them with an offset, such as
  `019e51 read_input+0x48`, and so do jump and call targets in disassembly, such as
  `je 19e47  <read_input+0x3e>`; data addresses show only an exact label. With
  `--labels FILE`, labels load from the file and each change rewrites it sorted, so
  findings carry over between sessions; comment lines are not kept. Keep label
  files with the game images, outside tracked source.
- Hardware registers have the vendor's names, such as `P_IOA_Data` or `P_SPU_ChPan[3]`, wherever
  a data address is printed, and commands take them as addresses. Disassembly adds the name of
  the memory an instruction uses, `r1 = [78f0]  ; P_CHA_Ctrl`, and a question mark when the
  instruction only holds the number, `r3 = 7860  ; P_IOA_Data?`. A label replaces the name. The lists are in
  `src/GeneralPlus.Diagnostics/Registers`; no register header for GPL162xx is public, so
  its list has only the registers this project's model confirms.
- `xref ADDRESS` lists the instructions that may call, jump to, read, write or modify an
  address, or hold it as a number, which can be a pointer:

  ```text
  > xref player_x
  possible references to 001901 player_x: 2
    read   019d60 move  r1 = [1901]
    write  019d71 move+0x11  [1901] = r1
  ```

  It decodes all memory as it is mapped now, so banks not switched in are not searched,
  and data can look like an instruction; matches followed by invalid instructions are only
  counted. Memory below 40 can be named in a single word, which data matches easily, so
  expect many false results there. Accesses through a register or DS are not found, nor
  numbers held in six bits, nor an instruction after data that ends in FF80 when the two
  read as one extended instruction: `watch` and `hits` show the accesses that really happen.
- A stop prints its reason, the scheduler steps stepped (omitted when frames ran at full speed), frame and PC, the access for a watchpoint, the call
  stack and the last 16 instructions stepped (decoded from memory as it is at the
  stop). The call stack lists the return addresses of the calls in progress,
  innermost first; `backtrace` prints it for the current position. The session
  tracks the calls it steps, so the list is exact but starts at the first call
  stepped: calls already in progress when stepping began are not known.
- `state` prints frame, cycle and instruction counts, the PC and run mode,
  registers, interrupt enables, input levels, breakpoints, watchpoints and interrupt stops; on
  GPL951xx also RTC ticks, the microphone and ADC levels. `peripherals` prints the
  non-zero register **shadows** at 0x7000–0x7FFF, then the serial flash state and RTC
  ticks, or on GPL162xx the NAND position, NAND and EEPROM bytes transferred, completed
  DMA transfers and the hardware the firmware used that the model is known to lack. It ends
  with the registers read since the session started that have no handler: `unanswered reads`
  always returned zero and were never written, the mark of hardware nobody noticed is
  missing (or of a status flag that stayed clear), and `watch ADDRESS 1 r` finds the reader; `read before written`
  returned zero until firmware wrote them, and `read back only` returned what firmware
  had stored; both are mostly settings, but can be status the model lacks. Start from a cold boot, since writes made before a save are
  not known. `peripherals` and `memory`
  do not consume FIFOs, read the RNG or advance time; shadows can differ from a
  live peripheral read.
- `input ACTION [VALUE]` accepts the [shared device actions](../../docs/DEVELOPMENT_TOOLS.md).
- `search` finds where the game keeps a value, such as lives or money, by how it changes:

  ```text
  search start
  search = 100
  play D:\Debug\buy-something.txt
  search = 99
  ```

  - `search start` takes every word of internal RAM, `search start ADDRESS WORDS` a range,
    as external RAM of GPL162xx boards.
  - `search = VALUE` and `search != VALUE` compare with a number.
  - `search changed`, `same`, `up`, `down`, `+N` and `-N` compare with the last search, for
    values the screen shows only as a bar or picture.
  - `search` lists what is left, and `search undo` takes the last step back.

  Run the game between two searches without changing the value and use `search same` to drop
  counters and timers. Then `watch` an address that is left for the code that uses it. A game
  can keep a score as separate digits, or two small values in one word; search by change then.
- `bookmark NAME` remembers the moment and `back NAME` returns to it, as often as you like, to
  try something else from the same place; `back` alone returns to the last one used, and
  `bookmarks` lists them:

  ```text
  bookmark door
  search start
  play D:\Debug\buy-something.txt
  search down
  back door
  search up
  ```

  A bookmark holds the machine, its storage and clock, the inserted card with what the game
  wrote to it, and the inputs: what is held, and movements under way such as a turning wheel or
  a shake. Only an NFC card passing the reader starts its reading over. Breakpoints,
  watchpoints, interrupt stops, labels and the memory search carry on, so a search can compare
  the two moments. The register gaps `peripherals` lists start anew. Bookmarks end with the
  session; `save PATH` keeps a moment for longer.
- `load PATH` continues from another save of the same game, which is only read. Everything set stays, as
  after `back`. A save from before a chapter, a shop or a fight is the quickest way to reach its code.
- `video` takes the picture apart, as the PPU registers describe it at the stop:
  - `video` lists the background pages with their sizes, scroll, addresses and effects.
  - `video sprites` lists the sprites that have a pixel on the screen.
  - `video pixel X Y` names everything at a place of the captured picture, the topmost
    first: the page, tile, map entry and graphics address, or the sprite, and the palette
    entry. `watch` on the map or graphics address then finds the code that wrote it.
  - `video dump NEW_DIRECTORY` writes the picture, each page, the sprites and the palette
    as PNG files. Layers are unblended and unfaded, magenta where they have no pixel.

  It draws with the machine's own renderer from a copy of the registers, so it does not
  change the machine. Where a line interrupt changes registers down the screen, only the
  last settings are known; `video pixel` says when its colour is not the one shown. Boards
  with an external LCD have no PPU picture.
- `sound` lists the channels playing at the stop: sample address, format, rate, volume and
  envelope. `sound start` records every source apart while the game runs, steps or plays a
  script, and `sound stop NEW_DIRECTORY` writes:
  - `mix.wav`, what the game played;
  - `channel-NN.wav` for each channel heard, at the volume it has in the mix;
  - `dac.wav` and `software.wav` for sound that firmware makes itself;
  - `notes.csv`, each start of a channel with its time, sample address and settings.

  All tracks start together. Music drivers often play an instrument on whichever channel is
  free, so one track can hold several; the sample addresses tell them apart. To find what makes a noise, listen to the channels alone, look
  up its sample address in `notes.csv`, and `watch` the channel's registers (0x7c00 plus 16
  words a channel) for the code that starts it. Recording does not change the game.
- `export` writes the game's code for [Ghidra](../GeneralPlus.Ghidra/README.md), which shows it as C.
  `export start` records every instruction that runs, `export stop NEW_DIRECTORY` writes:
  - `memory.bin`, the whole memory at the end. Code that was replaced is put back where no other
    code ran.
  - `overlay_*.bin`, replaced code that shares its place with other code.
  - `code.txt`, a list of what ran, functions, calculated calls and jumps, calls to replaced code, labels
    and register names.

  Start before the code is loaded, best at a cold boot, and visit the parts of the game you want to
  read: code that was never loaded is not in the export. While it records, frames are stepped, which is
  slower. `back` and `load` carry on recording, so one export can cover several saves.
- `capture PATH` and `save PATH` require a new filename; existing files are preserved.
- A guest execution error leaves the session available for inspection, but further
  execution requires going `back` to a bookmark or a fresh debugger process.

Debug stepping prioritizes observation over speed: around 50 to 110 nanoseconds per
instruction on a desktop PC. Running frames with nothing to stop at is faster, also because
waiting loops are skipped. Stepping disables CPU
direct memory access while observing it. Normal emulation keeps its optimized
execution paths. Listings are tested against what
the CPU does with every opcode.

`card PATH` inserts a validated expansion image into a supported profile's external SPI slot. `card-info` prints its original image identity and current header, including pairing writes. `eject` removes it. Input card files are read only. `save PATH` records which card is inserted and its SPI transaction, not its contents; after loading such a save, `card PATH` with the same image file continues the transaction.
