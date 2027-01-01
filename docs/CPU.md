# µ'nSP 2.0 CPU

The CPU core shared by every chip family the emulator models. Only instruction-set level 2.0 is implemented; chips with an older µ'nSP are out of scope. What each chip adds around the CPU (memory map, interrupts, peripherals) is described per family, starting with [GPL951xx](gpl951xx/HARDWARE_STATUS.md).

## Status

| Subsystem | Basis | Checked by | Not established |
|---|---|---|---|
| CPU instruction semantics | MAME u'nSP core, ported and extended | Synthetic unit tests; block, compiled and single-step differential tests; whole-ROM traces | Deliberate differences from the C++ reference: stores to `[imm6]` and extended stores to `[BP+imm6]` do not perform the reference's unused operand read (which could trigger read side effects in I/O); arithmetic shift right keeps 16-bit results where the reference stores a sign-extended 32-bit value; a few `ed`/`ef` forms differ only in that representation; RETI after a FIQ, DIVQ and MULS us are corrected (see the [GPL951xx reference audit](gpl951xx/REFERENCE_AUDIT.md), which records how firmware established them) |
| Instruction timing | unSP Programmer's Guide 6.1, 6.3 and Appendix D | Synthetic cycle tests per form and dependency rule | Appendix D gives RETF/RETI 2 cycles (nested RETI 3); the guide's main tables give 6/7. Appendix D is used throughout |
| Block execution | Exact by construction: pre-decoded runs of read-only or change-tracked code with timing resolved at decode; a block leaves at bus accesses, taken jumps, unpredicted returns and wherever an event or interrupt could fall | Randomized block versus instruction-by-instruction differential tests; per-opcode access tests; bit-identical whole-ROM traces | None known: not an approximation of the hardware |

## Implementation provenance

Instruction dispatch is table-driven (`UnspCpu.Dispatch.cs`): each opcode maps once to a handler chosen by its form; ALU handlers pass a constant operation to an inlined body per operand form, which calls `DoBasicAluOps` (plain methods rather than generics over the operation, which WebAssembly AOT cannot compile). The C++ entry points `execute_one` and `execute_fxxx_group` were dispatch-only (no instruction semantics); the table replaces `execute_fxxx_group`, which was removed, and calls its eight sub-group handlers directly. Push, pop/reti and indirect-operand decoding were extracted from `execute_remaining` unchanged and are shared by the table and the generic decoder. RAM, the boot ROM and the unbanked XIP flash window are accessed directly by the CPU (`UnspCpu.DirectMemory.cs`), where the chip's `UnspMemoryLayout` places them (on GPL951xx: RAM below 0x7000, the boot ROM at 0x8000-0x8fff with the reset vector in its last word, flash from 0x9000), as they have no access side effects.

The interpreter follows .NET naming. Methods carried over from the C++ reference (`src/cpu/cpu.cpp` and the MAME u'nSP sources it adapts) keep the reference's words in PascalCase, so each maps directly to its original: `ExecuteRemaining` is `execute_remaining`, `ExecuteFxxx000Group` to `ExecuteFxxx111Group` and `ExecuteFxxx101Base` are the `execute_fxxx_*` sub-groups, `ExecuteExxxGroup`, `ExecuteExtendedGroup`, `ExecuteExtendedOperation`, `ExecuteDivq`, `ExecuteMuls`, `DoBasicAluOps`, `UpdateNz`, `UpdateNzsc`, `AddLpc`, `GetDs`/`SetDs`, `GetFr`/`SetFr`, `TriggerIrq`, `TriggerFiq`, `CheckIrqs`, `StandardIrqCallback`, `SetStateUnsynced` and `UnimplementedOpcode` likewise. `ExecuteInstruction` is the reference's `execute_one`. Register indices `REG_SP` to `REG_PC` are `SpIndex`, `R1Index` to `R4Index`, `BpIndex`, `SrIndex` and `PcIndex`, and `REG_SR1` to `REG_SR4` (the secondary bank) are `SecondaryR1Index` to `SecondaryR4Index`. The interrupt line and flag constants use the public `FiqLine`, `Irq0Line`, `BreakLine`, `Negative`, `Zero`, `Sign` and `Carry`, with `NegativeShift` to `CarryShift` for the flag positions. The reference fixes `m_iso`, the u'nSP instruction-set level, at 20 (ISA 2.0), so its `m_iso >= 12` and `m_iso >= 20` opcode guards were always true and are omitted; only ISA 2.0 is modelled.

Arithmetic with an `[A16]` destination takes the register in the lowest bits first: `Rs # Rd`, or `Rb # Ra` in the extended form. The guide writes `[A16] = Rd # Rs` (4.1.2) and `Ra # Rb` (6.2), but that is only the assembly syntax: note v of GeneralPlus's *u'nSP Instruction Set Summary* (V1.1, page 9) lists the operands of both forms in the order used here. For the base form compiled code shows the order: for `x -= y` it loads x into the register in bits 2-0 and y into the one in bits 11-9, hundreds of times in three multi-game images. No tested image appears to use the extended form with two different registers, so there the order rests on that table alone; the reference computes `Ra # Rb`.

The guide's description of POP (page 69) says it sets N and Z from the last register popped. The CPU, like the reference, leaves the flags alone unless SR is popped; no hardware check exists.

MULS advances its two pointers by the operand count. The reference added to wider variables and addressed [rd + i] without wrapping, so a pointer near 0xffff left a register above 16 bits, which later multiplies read in full. The registers are 16 bits and the operands lie in the first 64K words without DS: `ExecuteMulsSs` wraps the pointers and the operand addresses at 0xffff.

A DS-relative pointer that wraps steps DS (SR bits 15-10). The reference adds or subtracts 0x400 on SR held in a wider variable, so a step past DS 63 or below 0 leaves bits above 15 that no guest read sees (every DS read masks to six bits) and that the next PC write cleared; only diagnostics observed them, and every execution path had to clear them alike. SR is a 16-bit register, so `StepDataSegment` keeps it at 16 bits: DS wraps within its six bits, with identical guest behaviour.

Block execution (`UnspCpu.Blocks.cs`) is an execution-engine optimization with no hardware-model change. Runs of specialized ALU forms, specialized extended operations, shifted and rotated register operations, signed and unsigned multiplies, extended ALU operations with a 16-bit immediate, bit operations (only without a block compiler, which does not translate them), pushes and pops of R0-R5, extended pushes and pops of R8-R15 and conditional jumps from the boot ROM and XIP flash are decoded once along the jumps' fall-through paths, following calls and gotos to their targets in the same memory region and predicting that returns (retf and other pops ending at PC) go back to a followed call, leaving the block when one does not; a reti ends the block, whose end applies its extra nested cycle and the one-instruction delay before the next interrupt sample, with dependency stalls between their instructions resolved at decode time from the data accesses each opcode always makes. Every instruction still adds its cycles and counts as it completes. Blocks skip only the run loop's checks after each instruction, so a block starts only when its worst-case cycles fit the scheduler's budget and no interrupt is acceptable, and it re-checks after any instruction that reached the bus and stops at a taken jump. Flash erase, program and image loads invalidate decoded blocks, and no block starts in an empty boot region during independent boot, so execution there reaches the trap. Everything else, and every run with wait states, loop recording or a limited instruction count, uses the instruction-by-instruction path, which remains the reference. Tests check each block opcode's assumed data accesses against that path, a randomized test compares blocks with single stepping on random code, budgets, interrupt lines and register writes, and whole-ROM traces are identical with and without blocks.

A chip that runs code from writable memory reports every changed word (`UnspCpu.WritableCode.cs`). One bit per word marks what decoding read, so data next to code costs nothing; a changed marked word discards the blocks, and a running block leaves after the write. Writes to internal RAM normally bypass the bus. Code in its first 1024 words, where firmware keeps routines it calls often, is decoded too, and RAM writes below the end of that code then go through the bus, which reports them. Code further up in RAM still runs one instruction at a time: it lies beside the stack, whose writes would become slower. So does all code in RAM while a block compiler is attached, because compiled code stores to RAM directly.

CPU timing is independently implemented from Generalplus's [unSP Programmer's Guide v1.0](https://github.com/GMMan/punitapichan-notes/blob/master/docs/arch/unSP%20Programmer%27s%20Guide.pdf), sections 6.1 and 6.3 and Appendix D, available through GMMan's notes. The former game-selectable half-cost workaround is removed. Every GPL951xx session uses the same instruction timing, dependency history and clock-control behavior in both BIOS modes. The inherited C++ `CycleBudget` charges were active, not unused; they have been replaced by the documented model. The field remains serialized as the last instruction's negative CPU-cycle cost.

The timing implementation accounts for instruction width/addressing, taken branches, stack operations, extended instructions, multiplication/MULS, FIR movement, shared operand buses, memory-controller wait callbacks, address/shifter dependencies, read-after-write/branch stalls, bank changes and multiply forwarding. Dependency accounting follows instruction boundaries; it is not a cycle-by-cycle speculative pipeline simulation. Appendix D is used consistently for return/control-flow formulas: its zero-wait RETF/RETI cost is 2 (nested RETI 3), while the main section's return tables list 6/7. This documentation conflict remains a hardware-verification item. No game-specific timing contracts or code-address exceptions remain.

## Disassembler

The diagnostics disassembler adapts MAME's `unspdasm*.cpp` at revision
`ef4b85092f1b3709ddca0ee74ce5cc5de5d2793e`, restructured into partial files by opcode
group, with branch, call and far-jump targets also returned as data. It covers
µ'nSP 2.0 only and is maintained directly.

It no longer reproduces the reference's text, which disagrees with execution:

- Extended forms that write to `[A16]` list the operands in the order the CPU uses,
  `[A16] = Rb # Ra`.
- Two-word forms whose register fields differ are listed with both words instead of
  as a one-word `<BAD>`, which put everything after them out of step.
- An extended register-mode store is listed as the memory write the CPU makes.
- A push or pop of no registers is `<BAD>`.

`ListingExecutionTests` runs every base and extended opcode and carries out its listing
separately, from the text alone: length, registers, flags and memory writes must
agree. Not compared are encodings the CPU does not implement, control operations,
MULS and divisions, and PC as an operand of two-word instructions. A second test pins
the text itself.
