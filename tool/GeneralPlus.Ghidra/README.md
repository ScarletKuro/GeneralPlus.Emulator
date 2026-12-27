# u'nSP 2.0 for Ghidra

Adds the CPU of the GPL951xx and GPL162xx to [Ghidra](https://github.com/NationalSecurityAgency/ghidra),
to disassemble and decompile games.

## Install

Tested with Ghidra 12.2. Copy this folder into `Ghidra/Processors` of the Ghidra installation and
restart Ghidra. The first use takes a few seconds longer, because Ghidra compiles the module.

Import memory as **Raw Binary** and choose the language `GeneralPlus-unSP:LE:16:2.0`. Addresses count
16-bit words, as in the [debugger](../GeneralPlus.Debug/README.md).

A game's image file is not its memory: games copy code into RAM and switch flash banks.

## What to expect

[check-ghidra.ps1](../../scripts/check-ghidra.ps1) runs every opcode in Ghidra and in the emulator's CPU
and compares registers, flags, memory writes and the next address. These are the known limits:

- A write to SR changes DS and the flags. The code segment (CS) it also contains is not followed.
- `divs` and `divq` appear in the C code as functions with those names.
- FIR_MOV, the second register bank and nested interrupts are assumed to be off when decompiling.
- Unusual instructions that calculate into PC, or step SR or PC as a pointer, do not decode.
- Far pointers, which combine DS with a register, often stay visible as calculations in the C code.

## License

Apache License 2.0, like Ghidra; see [LICENSE](LICENSE). The rest of this repository is GPL-2.0-or-later.

[ghidra-unSP](https://github.com/SamuelWAnderson45/ghidra-unSP) added earlier versions of this CPU to
Ghidra first. This module is written separately, from GeneralPlus's documents, and both can be installed
side by side.
