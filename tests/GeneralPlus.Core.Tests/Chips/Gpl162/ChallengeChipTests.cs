// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Storage;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

/// <summary>Questions the chip through port A as firmware does.</summary>
public sealed class ChallengeChipTests
{
    private const uint Data = 0x7860;
    private const uint Buffer = 0x7861;
    private const uint Direction = 0x7862;
    private const uint Attribute = 0x7863;
    private const int DataPin = 1 << 8;
    private const int ClockPin = 1 << 12;
    private const int ModeShift = 10;
    private const int Masked = 1;
    private const int Sequence = 2;
    private const int Load = 3;

    private static Gpl162xx Chip()
    {
        var image = new byte[0x20000];
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2 * 0xfff7), 0x9000);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2 * 0x9000), 0xee41); // jump to self
        var chip = new Gpl162xx(image, CartridgeFormat.Rom);
        chip.ConnectChallengeChip(new PortPin(0, 8), new PortPin(0, 12), new PortPin(0, 10), new PortPin(0, 11));
        chip.Write(Attribute, 0x3f00);
        chip.Write(Direction, 0x3f00);
        return chip;
    }

    private static void Clock(Gpl162xx chip, int mode, bool data = false)
    {
        int levels = (mode << ModeShift) | (data ? DataPin : 0);
        chip.Write(Buffer, (ushort)levels);
        chip.Write(Buffer, (ushort)(levels | ClockPin));
        chip.Write(Buffer, (ushort)levels);
    }

    private static void Send(Gpl162xx chip, byte value)
    {
        for (int bit = 7; bit >= 0; bit--)
        {
            Clock(chip, 0, ((value >> bit) & 1) != 0);
        }
    }

    private static byte Receive(Gpl162xx chip)
    {
        int value = 0;
        for (int bit = 0; bit < 8; bit++)
        {
            value = (value << 1) | ((chip.Read(Data) & DataPin) != 0 ? 1 : 0);
            Clock(chip, 0);
        }
        return (byte)value;
    }

    private static void Compute(Gpl162xx chip, int answer)
    {
        Clock(chip, answer);
        Clock(chip, 0);
        Clock(chip, Load);
    }

    [Theory]
    [InlineData(Masked, 0x00, 0x5a)]
    [InlineData(Masked, 0xc3, 0x99)]
    [InlineData(Sequence, 0x00, 0x01)]
    [InlineData(Sequence, 0x01, 0x03)]
    [InlineData(Sequence, 0x80, 0x00)]
    [InlineData(Sequence, 0xff, 0xfe)]
    public void ItAnswersAByte(int answer, byte question, byte expected)
    {
        Gpl162xx chip = Chip();
        Send(chip, question);
        Compute(chip, answer);
        chip.Write(Direction, 0x3e00);
        Assert.Equal(expected, Receive(chip));
    }

    [Fact]
    public void ItsLevelWinsOverAPinLeftAsAnOutput()
    {
        Gpl162xx chip = Chip();
        Send(chip, 0xf0);
        Assert.Equal(0, chip.Read(Data) & DataPin);
        Compute(chip, Masked);
        Assert.Equal(0xaa, Receive(chip));
    }

    [Fact]
    public void LoadingWithoutAnAnswerClearsTheQuestion()
    {
        Gpl162xx chip = Chip();
        Send(chip, 0x77);
        Compute(chip, Masked);
        for (int i = 0; i < 8; i++)
        {
            Clock(chip, Load);
        }
        Compute(chip, Sequence);
        Assert.Equal(0x01, Receive(chip));
    }

    [Fact]
    public void ACheckpointKeepsAHalfReadAnswerAndAResetForgetsIt()
    {
        Gpl162xx saved = Chip();
        Send(saved, 0x3c);
        Compute(saved, Masked);
        Clock(saved, 0);
        Clock(saved, 0);
        byte[] checkpoint = saved.CreateCheckpoint();
        Gpl162xx running = Chip();
        Send(running, 0xff);

        Assert.True(running.TryRestoreCheckpoint(checkpoint, out string? error), error);
        Assert.Equal(checkpoint, running.CreateCheckpoint());
        Assert.Equal(Receive(saved), Receive(running));

        running.Reset();
        Gpl162xx fresh = Chip();
        fresh.Reset();
        Assert.Equal(fresh.CreateCheckpoint(), running.CreateCheckpoint());
    }
}
