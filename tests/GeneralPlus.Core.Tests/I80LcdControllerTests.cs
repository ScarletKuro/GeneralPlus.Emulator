// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Hardware;
using GeneralPlus.Core.Storage;
using GeneralPlus.Core.Video;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class I80LcdControllerTests
{
    [Fact]
    public void WindowWritesWrapRowsAndDecodeRgb565()
    {
        var lcd = new I80LcdController();
        lcd.WriteCommand(0x11);
        lcd.WriteCommand(0x29);
        Window(lcd, 0x2a, 0, 1);
        Window(lcd, 0x2b, 0, 1);
        lcd.WriteCommand(0x2c);
        lcd.WriteData(0xf800);
        lcd.WriteData(0x07e0);
        lcd.WriteData(0x001f);
        lcd.WriteData(0xffff);
        var pixels = new uint[4];

        lcd.Render(pixels, 2, 2);

        Assert.Equal(0xffff0000u, pixels[0]);
        Assert.Equal(0xff00ff00u, pixels[1]);
        Assert.Equal(0xff0000ffu, pixels[2]);
        Assert.Equal(0xffffffffu, pixels[3]);
        lcd.WriteData(0);
        lcd.Render(pixels, 2, 2);
        Assert.Equal(0xff000000u, pixels[0]);
    }

    [Fact]
    public void DisplayOffAndSleepKeepStoredPixelsButBlankTheScreen()
    {
        var lcd = new I80LcdController();
        lcd.WriteCommand(0x2c);
        lcd.WriteData(0xf800);
        var pixels = new uint[1];
        lcd.Render(pixels, 1, 1);
        Assert.Equal(0xff000000u, pixels[0]);
        lcd.WriteCommand(0x11);
        lcd.WriteCommand(0x29);
        lcd.Render(pixels, 1, 1);
        Assert.Equal(0xffff0000u, pixels[0]);
        lcd.WriteCommand(0x10);
        lcd.Render(pixels, 1, 1);
        Assert.Equal(0xff000000u, pixels[0]);
        lcd.WriteCommand(0x11);
        lcd.WriteCommand(0x28);
        lcd.Render(pixels, 1, 1);
        Assert.Equal(0xff000000u, pixels[0]);
    }

    [Fact]
    public void SocI80RegistersDriveTheDisplayAndCheckpointRestoresIt()
    {
        Gpl951xx machine = SyntheticMachine.Create();
        machine.ConfigureDisplay(320, 240, externalLcd: true);
        Command(0x11);
        Command(0x29);
        Command(0x2c);
        Data(0xf800);
        machine.Render();
        Assert.Equal(0xffff0000u, machine.Pixels[0]);
        byte[] checkpoint = machine.CreateCheckpoint();
        Assert.Equal(3u, BinaryPrimitives.ReadUInt32LittleEndian(checkpoint.AsSpan(8)));
        Gpl951xx restored = SyntheticMachine.Create();

        Assert.True(restored.TryRestoreCheckpoint(checkpoint, out string? error), error);

        Assert.Equal(320, restored.PixelWidth);
        Assert.Equal(240, restored.PixelHeight);
        Assert.True(restored.UsesExternalLcd);
        Assert.True(checkpoint.AsSpan().SequenceEqual(restored.CreateCheckpoint()));
        restored.Render();
        Assert.Equal(0xffff0000u, restored.Pixels[0]);

        void Command(ushort command)
        {
            machine.Bus.Write(0x705b, command);
            machine.Bus.Write(0x7050, 0x81);
        }

        void Data(ushort data)
        {
            machine.Bus.Write(0x705b, data);
            machine.Bus.Write(0x7050, 0xa1);
        }
    }

    [Fact]
    public void CorruptExtendedCheckpointRollsBackDisplayConfiguration()
    {
        Gpl951xx machine = SyntheticMachine.Create();
        machine.ConfigureDisplay(320, 240, externalLcd: true);
        byte[] original = machine.CreateCheckpoint();
        byte[] corrupt = (byte[])original.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(corrupt.AsSpan(Gpl951xx.CheckpointHeaderSize), int.MaxValue);
        BinaryPrimitives.WriteUInt64LittleEndian(corrupt.AsSpan(36),
            PersistenceHash.Compute(corrupt.AsSpan(Gpl951xx.CheckpointHeaderSize)));

        Assert.False(machine.TryRestoreCheckpoint(corrupt, out _));

        Assert.True(original.AsSpan().SequenceEqual(machine.CreateCheckpoint()));
    }

    private static void Window(I80LcdController lcd, ushort command, int minimum, int maximum)
    {
        lcd.WriteCommand(command);
        lcd.WriteData((ushort)(minimum >> 8));
        lcd.WriteData((ushort)(minimum & 255));
        lcd.WriteData((ushort)(maximum >> 8));
        lcd.WriteData((ushort)(maximum & 255));
    }
}
