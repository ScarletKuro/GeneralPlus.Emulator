// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Core.Hardware;

namespace GeneralPlus.RuntimeBench;

/// <summary>
/// Small boot-ROM programs for cases found in review, each run compiled and
/// interpreted and compared after every frame (machine time, audio,
/// checkpoint). Desktop tests cannot run generated code; these run under
/// Node.js with the browser's block compiler (--regressions).
/// </summary>
internal static class RegressionPrograms
{
    private const int Frames = 30;

    private static readonly (string Name, ushort[] Program)[] Programs =
    [
        // A segmented pre-increment that wraps carries DS into SR bit 16; the
        // call clears it, as SetRegisterProgramCounter masks SR with 0xffc0.
        // Flag updates keep the bit, so it lasts in the routine until its
        // return pops SR. The routine loops, a block of its own, storing to
        // RAM so loop fast-forward cannot skip it: frames end inside it.
        ("segment carry before a call", [
            0x9109, 0x2000, // sp = 0x2000
            0x9909, 0x0300, // r4 = 0x300
            0xfe3f,         // loop: ds = 63
            0x9509, 0xffff, // r2 = 0xffff
            0x92fa,         // r1 = ds:[++r2]: r2 wraps, DS carries past bit 15
            0xf040, 0x800b, // call 0x800b
            0xee47,         // jmp loop
            0x9709, 0x0010, // 0x800b: r3 = 16
            0xd2d4,         // inner: [r4++] = r1
            0xb90c, 0x0fff, // r4 &= 0x0fff
            0x2641,         // r3 -= 1
            0x4e45,         // jne inner
            0x9a90,         // retf
        ]),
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
        ]),
    ];

    /// <summary>Runs every program; returns 0 when all match, 2 at the first difference.</summary>
    public static int Run(BlockCompiler compiler)
    {
        foreach ((string name, ushort[] program) in Programs)
        {
            Gpl951xx compiled = CreateMachine(program);
            Gpl951xx interpreted = CreateMachine(program);
            compiled.Cpu.BlockCompiler = compiler;
            for (int frame = 1; frame <= Frames; frame++)
            {
                compiled.RunFrame();
                interpreted.RunFrame();
                string? difference = compiled.Cycles != interpreted.Cycles ? "machine time"
                    : !compiled.Audio.SequenceEqual(interpreted.Audio) ? "audio output"
                    : !compiled.CreateCheckpoint().AsSpan().SequenceEqual(interpreted.CreateCheckpoint()) ? "machine state"
                    : null;
                if (difference is not null)
                {
                    Console.WriteLine($"{name}: compiled execution differs in {difference} at frame {frame}");
                    return 2;
                }
            }
            Console.WriteLine($"{name}: {Frames} frames match ({compiled.Cpu.CompiledBlocks} blocks compiled, {compiled.Cpu.UncompilableBlocks} not compilable, {compiled.Instructions} instructions)");
            compiled.Cpu.BlockCompiler = null;
        }
        return 0;
    }

    private static Gpl951xx CreateMachine(ushort[] program)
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
