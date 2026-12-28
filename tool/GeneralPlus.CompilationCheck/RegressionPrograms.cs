// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Core.Chips.Gpl951;

namespace GeneralPlus.CompilationCheck;

/// <summary>
/// Small boot-ROM programs for cases found in review, each run compiled and
/// interpreted and compared after every frame (machine time, audio,
/// checkpoint). Desktop tests cannot run generated code; these run under
/// Node.js with the browser's block compiler (<c>regressions</c>).
/// </summary>
internal static class RegressionPrograms
{
    private const int Frames = 30;

    private static readonly (string Name, ushort[] Program, bool CheckCallSr)[] Programs =
    [
        // Observe SR at a bus write inside the callee, before RETF, loop
        // recording or EndExecution could hide bits above 15: EndExecution
        // synchronizes PC and SR through the interpreter's mask, so a
        // frame-end checkpoint alone cannot see them. Covers calls after a DS
        // step; an unmasked generated DS step passes here, as the call itself
        // clears the upper bits (the program below catches that).
        ("segment carry before a call", [
            0x9109, 0x2000, // sp = 0x2000
            0x9909, 0x0300, // r4 = 0x300
            0xfe3f,         // loop: ds = 63
            0x9509, 0xffff, // r2 = 0xffff
            0x92fa,         // r1 = ds:[++r2]: DS wraps, SR stays 16 bits
            0xf040, 0x800b, // call 0x800b: keeps SR within 16 bits
            0xee47,         // jmp loop
            0xd311, 0x780b, // 0x800b: marker write, observed before RETF
            0x9a90,         // retf
        ], true),
        // Block forms and register accesses: indirect post-increment, RAM
        // stores, a stable read, a plain store, a queued write, ALU, jumps.
        ("register accesses in a loop", [
            0x9709, 0x0040, // r3 = 0x40
            0x9509, 0x0200, // r2 = 0x200
            0x9909, 0x0300, // r4 = 0x300
            0x9ad2,         // loop: bp = [r2++]
            0xd2d4,         // [r4++] = r1
            0x9311, 0x705a, // r1 = [705a]
            0xdb1d, 0x705b, // [705b] = bp
            0xd91c, 0x7050, // [7050] = r4
            0x0441,         // r2 += 1
            0x2641,         // r3 -= 1
            0x4e4b,         // jne loop
            0xee52,         // jmp to the start
        ], false),
        // Every shifted form through the shift buffer. Only rotates read the
        // buffer into their operand, so one follows each other form, and the
        // compare changes the buffer without writing its register. Results
        // go to RAM so the state comparison sees them.
        ("shifted operations", [
            0x9b09, 0x0300, // bp = 0x300
            0x9309, 0x8421, // r1 = 0x8421
            0x9529,         // loop: r2 = r1 asr 2
            0x97a1,         // r3 = r1 ror 1
            0x9951,         // r4 = r1 lsl 3
            0x058b,         // r2 += r3 rol 2
            0x9769,         // r3 = r1 lsr 2
            0x89b4,         // r4 ^= r4 ror 3
            0x4544,         // cmp r2, r4 lsl 1
            0x9381,         // r1 = r1 rol 1
            0xd2d5,         // [bp++] = r1
            0xd4d5,         // [bp++] = r2
            0xd6d5,         // [bp++] = r3
            0xd8d5,         // [bp++] = r4
            0xbb0d, 0x0fff, // bp &= 0x0fff
            0x0243,         // r1 += 3
            0xee50,         // jmp loop
        ], false),
        // Both multiplies with operands of either sign: r1 and r2 only step
        // by odd constants (r1 by 0x9357 with its sign flip), so they cycle
        // through every value and the products never settle; feeding results
        // back into the operands let an earlier version fall into a zero
        // cycle. Extended register operations on R8-R15, including a
        // compare, write R9, R10 and R3; products and R10 go to RAM.
        ("results written to memory", [
            0x9309, 0x8421, // r1 = 0x8421
            0x9509, 0x0123, // r2 = 0x123
            0x231a, 0x0300, // loop: [0300] = r2 - r1
            0x331a, 0x0301, // [0301] = r2 - r1, carry
            0x631a, 0x0302, // [0302] = -r1
            0x831a, 0x0303, // [0303] = r1 ^ r2
            0x931a, 0x0304, // [0304] = r1
            0x431a, 0x0000, // cmp r2, r1
            0x1703,         // r3 += r3, carry
            0xd71b, 0x0305, // [0305] = r3
            0x0245,         // r1 += 5
            0x0443,         // r2 += 3
            0xee52,         // jmp loop
        ], false),
        ("multiplies and extended registers", [
            0x9b09, 0x0300, // bp = 0x300
            0x9309, 0x8421, // r1 = 0x8421
            0x9509, 0x7ff3, // r2 = 0x7ff3
            0x8309, 0x8000, // loop: r1 ^= 0x8000
            0xf30a,         // R4:R3 = r1 * r2, signed
            0xd6d5,         // [bp++] = r3
            0xd8d5,         // [bp++] = r4
            0xf20a,         // R4:R3 = r1 * r2, r1 unsigned
            0xd6d5,         // [bp++] = r3
            0xd8d5,         // [bp++] = r4
            0xff80, 0x0302, // r9 += r2
            0xff80, 0x8501, // r10 ^= r1
            0xff80, 0x960a, // r3 = r10
            0xff80, 0x4502, // cmp r10, r2
            0xd6d5,         // [bp++] = r3
            0xbb0d, 0x0fff, // bp &= 0x0fff
            0x0309, 0x1357, // r1 += 0x1357
            0x050a, 0x2469, // r2 += 0x2469
            0xee58,         // jmp loop
        ], false),
        // A multiply as the last of a block's 32 instructions, its product
        // read by the next block, which compiled code enters by chaining: the
        // multiplier result stalls that read a second cycle.
        ("multiply at the end of a block", [
            0x9b09, 0x0300, // bp = 0x300
            0x9309, 0x8421, // r1 = 0x8421
            0x9509, 0x7ff3, // r2 = 0x7ff3
            .. Enumerable.Repeat((ushort)0x4240, 31), // loop: cmp r1, 0 (31 times)
            0xf30a,         // R4:R3 = r1 * r2, signed: the block's 32nd instruction
            0xd8d5,         // [bp++] = r4: the next block reads the product at once
            0xbb0d, 0x0fff, // bp &= 0x0fff
            0x0309, 0x1357, // r1 += 0x1357
            0x050a, 0x2469, // r2 += 0x2469
            0xee68,         // jmp loop
        ], false),
        // MULS advances its 16-bit pointers, r1 wrapping from 0xffff to 0;
        // the extended forms then read 0, and their flags come from it.
        ("extended operands after a multiply-sum", [
            0x9b09, 0x0300,         // bp = 0x300
            0x9309, 0xffff,         // loop: r1 = 0xffff
            0x9509, 0x0400,         // r2 = 0x400
            0xf38a,                 // MR = [r1] * [r2], ss, 1: r1 wraps to 0
            0x9640,                 // r3 = 0
            0xff80, 0x0141, 0x0000, // r8 = r1 + 0: no carry from 16 bits
            0x1640,                 // r3 += 0 + carry
            0xd6d5,                 // [bp++] = r3
            0xff80, 0x0301,         // r9 += r1
            0x1640,                 // r3 += 0 + carry
            0xd6d5,                 // [bp++] = r3
            0xbb0d, 0x0fff,         // bp &= 0x0fff
            0xee52,                 // jmp loop
        ], false),
        // A DS wrap before each form the interpreter runs through a
        // register-mode handler: SR stays 16 bits, observed at each marker
        // write (observing the bus makes the write exit while the block stays
        // compiled). Without the 16-bit mask on the generated DS step it
        // fails at frame 12: compiled 0x10000, interpreted 0.
        ("status upper bits after register-mode forms", [
            0x9109, 0x2000,         // sp = 0x2000
            0xfe3f,                 // loop: ds = 63
            0x9509, 0xffff,         // r2 = 0xffff
            0x92fa,                 // r1 = ds:[++r2]: DS wraps, SR stays 16 bits
            0xe20a,                 // R4:R3 = r1 * r2, unsigned
            0xd311, 0x780b,         // marker write
            0xfe3f,                 // ds = 63
            0x9509, 0xffff,         // r2 = 0xffff
            0x92fa,                 // r1 = ds:[++r2]
            0xff80, 0x0341, 0x1234, // r9 = r1 + 0x1234
            0xd311, 0x780b,         // marker write
            0xfe3f,                 // ds = 63
            0x9509, 0xffff,         // r2 = 0xffff
            0x92fa,                 // r1 = ds:[++r2]
            0xff80, 0xc620,         // push r11, r10, r9, r8 to [sp]
            0xff80, 0x4620,         // pop r12, r13, r14, r15 from [sp]
            0xd311, 0x780b,         // marker write
            0xee5b,                 // jmp loop
        ], true),
        // The unsigned multiply and extended ALU operations with a 16-bit
        // immediate, with operands whose sign bits vary.
        ("unsigned multiplies and extended immediates", [
            0x9b09, 0x0300,         // bp = 0x300
            0x9309, 0x8421,         // r1 = 0x8421
            0x9509, 0x7ff3,         // r2 = 0x7ff3
            0x8309, 0x8000,         // loop: r1 ^= 0x8000
            0xe20a,                 // R4:R3 = r1 * r2, unsigned
            0xd6d5,                 // [bp++] = r3
            0xd8d5,                 // [bp++] = r4
            0xff80, 0x0341, 0x1234, // r9 = r1 + 0x1234
            0xff80, 0xc349, 0x1000, // test r9, 0x1000
            0xff80, 0x2649, 0x0101, // r3 = r9 - 0x0101
            0xd6d5,                 // [bp++] = r3
            0xbb0d, 0x0fff,         // bp &= 0x0fff
            0x0309, 0x1357,         // r1 += 0x1357
            0x050a, 0x2469,         // r2 += 0x2469
            0xee56,                 // jmp loop
        ], false),
        // Extended pushes and pops of R8-R15 through SP: four registers moved
        // to four others, then all eight pushed and popped back.
        ("extended pushes and pops", [
            0x9109, 0x06f0, // sp = 0x6f0
            0x9b09, 0x0300, // bp = 0x300
            0x9309, 0x8421, // r1 = 0x8421
            0x9509, 0x7ff3, // r2 = 0x7ff3
            0xff80, 0x0101, // loop: r8 += r1
            0xff80, 0x0302, // r9 += r2
            0xff80, 0x8501, // r10 ^= r1
            0xff80, 0x0702, // r11 += r2
            0xff80, 0xc620, // push r11, r10, r9, r8 to [sp]
            0xff80, 0x4620, // pop r12, r13, r14, r15 from [sp]
            0xff80, 0x960c, // r3 = r12
            0xd6d5,         // [bp++] = r3
            0xff80, 0x960f, // r3 = r15
            0xd6d5,         // [bp++] = r3
            0xff80, 0x8e20, // push r15 ... r8 to [sp]
            0xff80, 0x0e20, // pop r8 ... r15 from [sp]
            0xff80, 0x9608, // r3 = r8
            0xd6d5,         // [bp++] = r3
            0xbb0d, 0x0fff, // bp &= 0x0fff
            0x0309, 0x1357, // r1 += 0x1357
            0x050a, 0x2469, // r2 += 0x2469
            0xee60,         // jmp loop
        ], false),
    ];

    /// <summary>Runs every program; returns 0 when all match, 2 at the first difference.</summary>
    public static int Run(BlockCompiler compiler)
    {
        foreach ((string name, ushort[] program, bool checkCallSr) in Programs)
        {
            Gpl951xx compiled = CreateMachine(program);
            Gpl951xx interpreted = CreateMachine(program);
            compiled.Cpu.BlockCompiler = compiler;
            uint compiledUpperSr = 0;
            uint interpretedUpperSr = 0;
            int observations = 0;
            if (checkCallSr)
            {
                compiled.Bus.RegisterAccessed += (address, _, write) =>
                {
                    if (write && address == 0x780b)
                    {
                        observations++;
                        compiledUpperSr |= compiled.Cpu.State.Registers[6] & 0xffff0000;
                    }
                };
                interpreted.Bus.RegisterAccessed += (address, _, write) =>
                {
                    if (write && address == 0x780b)
                    {
                        interpretedUpperSr |= interpreted.Cpu.State.Registers[6] & 0xffff0000;
                    }
                };
            }
            for (int frame = 1; frame <= Frames; frame++)
            {
                compiled.RunFrame();
                interpreted.RunFrame();
                string? difference = compiledUpperSr != 0 || interpretedUpperSr != 0
                    ? $"callee SR upper bits (compiled={compiledUpperSr:x}, interpreted={interpretedUpperSr:x})"
                    : compiled.Cycles != interpreted.Cycles ? "machine time"
                    : !compiled.Audio.SequenceEqual(interpreted.Audio) ? "audio output"
                    : !compiled.CreateCheckpoint().AsSpan().SequenceEqual(interpreted.CreateCheckpoint()) ? "machine state"
                    : null;
                if (difference is not null)
                {
                    Console.WriteLine($"{name}: compiled execution differs in {difference} at frame {frame}");
                    compiled.Cpu.BlockCompiler = null;
                    return 2;
                }
            }
            if (compiled.Cpu.CompiledBlocks == 0 || (checkCallSr && observations == 0))
            {
                Console.WriteLine($"{name}: regression did not exercise compiled code or its observation point");
                compiled.Cpu.BlockCompiler = null;
                return 2;
            }
            Console.WriteLine($"{name}: {Frames} frames match ({compiled.Cpu.CompiledBlocks} blocks compiled, {compiled.Cpu.UncompilableBlocks} not compilable, {compiled.Instructions} instructions)");
            compiled.Cpu.BlockCompiler = null;
        }
        return BankedCodeProgram.Run(compiler);
    }

    /// <summary>A machine booting <paramref name="program"/> from the boot ROM at 48 MHz.</summary>
    internal static Gpl951xx CreateMachine(ushort[] program)
    {
        var boot = new byte[MemoryBus.BootRomSize];
        for (int index = 0; index < program.Length; index++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(index * 2), program[index]);
        }
        BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(boot.Length - 2), 0x8000);
        var machine = new Gpl951xx(boot);
        machine.Bus.Write(0x7807, 0x8009); // 96 MHz PLL / 2 = 48 MHz.
        return machine;
    }
}
