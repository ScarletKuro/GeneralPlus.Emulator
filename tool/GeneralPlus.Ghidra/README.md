# u'nSP 2.0 for Ghidra

Adds the CPU of the GPL951xx and GPL162xx to [Ghidra](https://github.com/NationalSecurityAgency/ghidra),
to disassemble and decompile games. [Decompile a game](../../docs/DECOMPILING.md) is the step-by-step guide.

## Install

Tested with Ghidra 12.2.

1. Download `GeneralPlus-ghidra12.2-VERSION.zip` from the
   [releases](https://github.com/ScarletKuro/GeneralPlus.Emulator/releases) after 4.0.0-preview.4. Do not unpack it.
2. In Ghidra's project window, choose **File → Install Extensions**, press **+** and pick the archive.
3. Restart Ghidra.

The first use takes a few seconds longer, because Ghidra compiles the module. An extension belongs to one Ghidra
version: with another one, Ghidra warns before installing it, and it may not work.

To use the source code instead, copy this folder into `Ghidra/Processors` of the Ghidra installation.
Install it only one way at a time.

## Open a game

A game's image file is not its memory: games copy code into RAM and switch flash banks. Record the code
while the game runs instead, with the [debugger](../GeneralPlus.Debug/README.md):

```text
export start
play D:\Debug\play-a-while.txt
export stop D:\Debug\game
quit
```

1. In Ghidra, import `memory.bin` from that directory as **Raw Binary** with the language
   `GeneralPlus-unSP:LE:16:2.0`.
2. Open it, and answer **No** when Ghidra offers to analyze it.
3. Open **Window → Script Manager** and run `LoadGeneralPlusExport.java`. It adds the replaced code,
   functions, labels and register names, analyzes the program and declares the functions' parameters.

Two more scripts are for later:

- `DeclareParameters.java` declares parameters again after you add functions. It leaves alone what you declared.
- `NameSourcesFromAssertions.java` finds the source files of functions in games that kept their assertions.

Addresses count 16-bit words, as in the debugger. Where two pieces of code used the same place, the one
that is not in `memory.bin` is in a block of its own, such as `overlay_1_000aeb`. Calls lead to the version
that ran. When one call reached several, the C code names the one the address leads to, and a comment
above it lists them all.

## What to expect

[check-ghidra.ps1](../../scripts/check-ghidra.ps1) runs every opcode in Ghidra and in the emulator's CPU
and compares registers, flags, memory writes and the next address. It also checks that calls in the C
code of a small program lead to the right versions of replaced functions. These are the known limits:

- A write to SR changes DS and the flags. The code segment (CS) it also contains is not followed.
- `divs` and `divq` appear in the C code as functions with those names.
- FIR_MOV, the second register bank and nested interrupts are assumed to be off when decompiling.
- Unusual instructions that calculate into PC, or step SR or PC as a pointer, do not decode.
- A function that starts with `halt_baddata` was usually never loaded while recording.
- Far pointers in parameters are found. Those in structures and global variables stay visible as
  calculations until you declare them, with a type such as `int *32`.

## License

Apache License 2.0, like Ghidra; see [LICENSE](LICENSE). The rest of this repository is GPL-2.0-or-later.

[ghidra-unSP](https://github.com/SamuelWAnderson45/ghidra-unSP) added earlier versions of this CPU to
Ghidra first. This module is written separately, from GeneralPlus's documents, and both can be installed
side by side.
