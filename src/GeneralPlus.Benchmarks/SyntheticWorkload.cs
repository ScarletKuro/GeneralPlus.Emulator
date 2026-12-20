// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl951xx;

namespace GeneralPlus.Benchmarks;

/// <summary>
/// A CPU workload shaped like compiled C, needing no ROM: a 32-bit counter in
/// a stack frame incremented with carry, a multiply, a call/return, and
/// compares against a limit that is never reached. Iterations change RAM, so
/// loop fast-forward never applies and every instruction executes.
/// </summary>
internal static class SyntheticWorkload
{
    private const uint FramePointer = 0x2000;

    private static readonly ushort[] Program =
    [
        0x9200,         // 8000: r1 = [bp+0]          counter low
        0x9401,         // 8001: r2 = [bp+1]          counter high
        0x0241,         // 8002: r1 += 1
        0x1440,         // 8003: r2 += 0 + carry
        0xd200,         // 8004: [bp+0] = r1
        0xd401,         // 8005: [bp+1] = r2
        0xf609,         // 8006: r4:r3 = r3 * r1
        0xf040, 0x8020, // 8007: call 0x8020
        0x9602,         // 8009: r3 = [bp+2]          limit low
        0x4701,         // 800a: cmp r3, r1
        0x4e4c,         // 800b: jne 8000
        0x9803,         // 800c: r4 = [bp+3]          limit high
        0x4902,         // 800d: cmp r4, r2
        0x4e4f,         // 800e: jne 8000
        0xee50,         // 800f: jmp 8000
    ];

    private const int SubroutineOffset = 0x20;
    private static readonly ushort[] Subroutine = [0x9a90]; // 8020: retf

    public static Gpl951xx CreateMachine()
    {
        var boot = new byte[MemoryBus.BootRomSize];
        Write(boot, 0, Program);
        Write(boot, SubroutineOffset, Subroutine);
        BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(boot.Length - 2), 0x8000);
        var machine = new Gpl951xx(boot);
        machine.Bus.Write(0x7817, 0x0018);
        machine.Bus.Write(0x7807, 0x8008); // 96 MHz, as firmware selects.
        machine.Cpu.State.Registers[0] = 0x1000;
        machine.Cpu.State.Registers[5] = FramePointer;
        machine.Bus.Write(FramePointer + 2, 0xffff);
        machine.Bus.Write(FramePointer + 3, 0xffff);
        return machine;
    }

    private static void Write(byte[] boot, int wordOffset, ushort[] words)
    {
        for (int index = 0; index < words.Length; index++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan((wordOffset + index) * 2), words[index]);
        }
    }
}
