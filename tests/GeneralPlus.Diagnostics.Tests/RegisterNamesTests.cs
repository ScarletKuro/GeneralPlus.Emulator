// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Machine;
using GeneralPlus.Diagnostics.Registers;
using Xunit;

namespace GeneralPlus.Diagnostics.Tests;

public sealed class RegisterNamesTests
{
    /// <summary>The families put different registers at one address.</summary>
    [Fact]
    public void EachFamilyHasItsOwnNames()
    {
        RegisterNames gpl951 = RegisterNames.For(TestMachine.Create());
        RegisterNames gpl162 = RegisterNames.For(NandMachine());

        Assert.Equal("P_I2C_Ctrl", gpl951.At(0x78c0));
        Assert.Equal("P_TimerA_Ctrl", gpl162.At(0x78c0));
        Assert.Equal("P_CHA_Data", gpl951.At(0x78f1));
        Assert.Equal("P_CHA_Data", gpl162.At(0x78f1));
        Assert.Null(gpl951.At(0x1901));
    }

    [Fact]
    public void RepeatedRegistersAreNumbered()
    {
        RegisterNames names = RegisterNames.For(TestMachine.Create());

        Assert.Equal("P_SPU_ChPan[31]", names.At(0x7c03 + (31 * 16)));
        Assert.Equal("P_Sprite_X[2]", names.At(0x7401 + (2 * 4)));
        Assert.True(names.TryFind("p_sprite_x[2]", out uint address));
        Assert.Equal(0x7409u, address);
    }

    /// <summary>A name must not hide a mistyped address: every one belongs to a register the chip has.</summary>
    [Fact]
    public void EveryNamedRegisterIsInTheRegisterSpace()
    {
        foreach (IMachine machine in new IMachine[] { TestMachine.Create(), NandMachine() })
        {
            RegisterNames names = RegisterNames.For(machine);
            for (uint address = 0; address < 0x10000; address++)
            {
                Assert.True(names.At(address) is null || address is >= RegisterMap.First and <= RegisterMap.Last);
            }
        }
    }

    private static Gpl162xx NandMachine()
    {
        var image = new byte[2 * 528];
        "PGandnandn"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(20), 0x300);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(24), 1);
        return new Gpl162xx(image);
    }
}
