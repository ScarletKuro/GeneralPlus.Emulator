// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl951xx;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class BlockStatusTests
{
    // A pre-increment that wraps steps DS; SR is a 16-bit register, so DS
    // wraps within it and nothing appears above bit 15, in blocks as stepped.
    private static readonly ushort[] Program =
    [
        0x9109, 0x2000,         // sp = 0x2000
        0xfe3f,                 // loop: ds = 63
        0x9509, 0xffff,         // r2 = 0xffff
        0x92fa,                 // r1 = ds:[++r2]
        0xe20a,                 // R4:R3 = r1 * r2, unsigned
        0xd311, 0x780b,         // marker write
        0xfe3f,
        0x9509, 0xffff,
        0x92fa,
        0xff80, 0x0341, 0x1234, // r9 = r1 + 0x1234
        0xd311, 0x780b,
        0xfe3f,
        0x9509, 0xffff,
        0x92fa,
        0xff80, 0xc620,         // push r11, r10, r9, r8 to [sp]
        0xff80, 0x4620,         // pop r12, r13, r14, r15 from [sp]
        0xd311, 0x780b,
        0xee5b,                 // jmp loop
    ];

    [Fact]
    public void DataSegmentWrapKeepsStatusSixteenBitsInBlocks()
    {
        var boot = new byte[MemoryBus.BootRomSize];
        for (int index = 0; index < Program.Length; index++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(index * 2), Program[index]);
        }
        BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(boot.Length - 2), 0x8000);
        var machine = new Gpl951xx(boot);
        machine.Bus.Write(0x7807, 0x8009);
        int markers = 0;
        uint upper = 0;
        machine.Bus.RegisterAccessed += (address, _, write) =>
        {
            if (write && address == 0x780b)
            {
                markers++;
                upper |= machine.Cpu.State.Registers[6] & 0xffff0000;
            }
        };

        machine.RunFrame();

        // The loop fast-forward skips the loop once it repeats; the first iterations run.
        Assert.True(markers >= 6, $"{markers} marker writes");
        Assert.Equal(0u, upper);
    }
}
