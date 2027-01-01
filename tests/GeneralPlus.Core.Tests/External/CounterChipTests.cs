// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Storage;
using Xunit;

namespace GeneralPlus.Core.Tests.External;

/// <summary>Drives the chip's lines as firmware does.</summary>
public sealed class CounterChipTests
{
    private const byte SetCarry = 0x09;
    private const byte SelectHigh = 0x0c;
    private const byte SelectLow = 0x16;

    private static void Send(CounterChip chip, byte value)
    {
        for (int bit = 7; bit >= 0; bit--)
        {
            bool data = ((value >> bit) & 1) != 0;
            chip.Update(true, true, data);
            Assert.True(chip.Ready);
            chip.Update(true, false, data);
            Assert.False(chip.Ready);
        }
    }

    private static void Command(CounterChip chip, byte command, byte? value = null)
    {
        Send(chip, command);
        if (value is byte number)
        {
            Send(chip, (byte)(number + command + 6));
        }
        chip.Update(false, false, false);
    }

    private static byte Receive(CounterChip chip, byte command)
    {
        Send(chip, command);
        int value = 0;
        for (int bit = 0; bit < 8; bit++)
        {
            Assert.True(chip.Drives);
            value = (value << 1) | (chip.Output ? 1 : 0);
            chip.Update(true, true, false);
            chip.Update(true, false, false);
        }
        Assert.False(chip.Drives);
        chip.Update(false, false, false);
        return (byte)value;
    }

    private static int Number(CounterChip chip) => Receive(chip, 0) | (Receive(chip, 1) << 8);

    private static CounterChip Holding(int number)
    {
        var chip = new CounterChip();
        Command(chip, 2, (byte)number);
        Command(chip, 3, (byte)(number >> 8));
        return chip;
    }

    [Fact]
    public void ItKeepsTheNumberItIsGiven()
    {
        Assert.Equal(0, Number(new CounterChip()));
        CounterChip chip = Holding(0xa5fe);
        Assert.Equal(0xa5fe, Number(chip));
        Assert.Equal(0xa5fe, Number(chip));
        chip.Reset();
        Assert.Equal(0, Number(chip));
    }

    [Theory]
    [InlineData(0x00fd, 4, 3, 0x0101)] // the carry counts as one more
    [InlineData(0x0100, 5, 1, 0x00ff)]
    [InlineData(0x0005, 5, 5, 0x0000)]
    public void TheCarryJoinsBothHalves(int number, byte command, byte value, int expected)
    {
        CounterChip chip = Holding(number);
        Command(chip, SetCarry);
        Command(chip, SelectLow);
        Command(chip, command, value);
        Command(chip, SelectHigh);
        Command(chip, command, 0);
        Assert.Equal(expected, Number(chip));
    }

    [Fact]
    public void ConstantsAreAddedAndSubtracted()
    {
        CounterChip chip = Holding(0x0110);
        Command(chip, 0x20);
        Command(chip, 0x2b);
        Command(chip, 2, 0x20);
        Command(chip, 3, 0x03);
        Command(chip, SetCarry);
        Command(chip, 0x38);
        Command(chip, 0x3b);
        Assert.Equal(0x0210, Number(chip));
        Command(chip, 0x30);
        Command(chip, 0x33);
        Assert.Equal(0x0321, Number(chip));
        Command(chip, 0x10);
        Command(chip, 0x1b);
        Assert.Equal(0x0110, Number(chip));
    }

    [Fact]
    public void LeavingTheReadyLineEndsAnUnfinishedCommand()
    {
        CounterChip chip = Holding(7);
        chip.Update(true, true, true);
        chip.Update(true, false, true);
        chip.Update(false, false, false);
        Assert.Equal(7, Number(chip));
    }

    /// <summary>On a board, the pins of port A reach the chip only as outputs, and its answers only as inputs.</summary>
    [Fact]
    public void ACheckpointKeepsAHalfReadNumber()
    {
        Gpl162xx saved = Board();
        SendOverPins(saved, 2);
        SendOverPins(saved, 0x5a + 8);
        saved.Write(0x7862, 0x38);
        saved.Write(0x7862, 0x30);
        SendOverPins(saved, 0);
        saved.Write(0x7862, 0x20);
        Assert.Equal(0b010, ReadBits(saved, 3));
        byte[] checkpoint = saved.CreateCheckpoint();
        Gpl162xx running = Board();
        SendOverPins(running, 0xff);

        Assert.True(running.TryRestoreCheckpoint(checkpoint, out string? error), error);

        Assert.Equal(checkpoint, running.CreateCheckpoint());
        Assert.Equal(0x1a, ReadBits(running, 5));
        running.Reset();
        Assert.Equal(Board().CreateCheckpoint(), ResetAgain(running));
    }

    private static byte[] ResetAgain(Gpl162xx chip)
    {
        chip.Write(0x7863, 0x38);
        chip.Write(0x7862, 0x30);
        return chip.CreateCheckpoint();
    }

    private static Gpl162xx Board()
    {
        var image = new byte[0x20000];
        image[(2 * 0xfff7) + 1] = 0x90;
        var chip = new Gpl162xx(image, CartridgeFormat.Rom);
        chip.ConnectCounterChip(new PortPin(0, 4), new PortPin(0, 5), new PortPin(0, 3));
        chip.Reset();
        chip.Write(0x7863, 0x38);
        chip.Write(0x7862, 0x30);
        return chip;
    }

    private static void SendOverPins(Gpl162xx chip, byte value)
    {
        for (int bit = 7; bit >= 0; bit--)
        {
            int data = ((value >> bit) & 1) << 4;
            chip.Write(0x7861, (ushort)(data | 0x20));
            Assert.Equal(8, chip.Read(0x7860) & 8);
            chip.Write(0x7861, (ushort)data);
            Assert.Equal(0, chip.Read(0x7860) & 8);
        }
    }

    private static int ReadBits(Gpl162xx chip, int count)
    {
        int value = 0;
        for (int bit = 0; bit < count; bit++)
        {
            value = (value << 1) | ((chip.Read(0x7860) >> 4) & 1);
            chip.Write(0x7861, 0x20);
            chip.Write(0x7861, 0);
        }
        return value;
    }
}
