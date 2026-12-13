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
        Assert.Equal(8u, BinaryPrimitives.ReadUInt32LittleEndian(checkpoint.AsSpan(8)));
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
    public void EightBitBusAssemblesEachPixelFromTwoTransfersHighByteFirst()
    {
        var lcd = new I80LcdController(busWidth: 8);
        lcd.WriteCommand(0x11);
        lcd.WriteCommand(0x29);
        Window(lcd, 0x2a, 0, 1);
        Window(lcd, 0x2b, 0, 0);
        lcd.WriteCommand(0x2c);
        // Firmware latches the colour shifted right by eight, then the colour
        // itself; the panel reads only the low byte of each transfer.
        lcd.WriteData(0x00f8);
        lcd.WriteData(0xf800);
        lcd.WriteData(0x0007);
        lcd.WriteData(0x07e0);
        var pixels = new uint[2];

        lcd.Render(pixels, 2, 1);

        Assert.Equal(0xffff0000u, pixels[0]);
        Assert.Equal(0xff00ff00u, pixels[1]);
    }

    [Fact]
    public void CommandOnEightBitBusDiscardsHalfAPixel()
    {
        var lcd = new I80LcdController(busWidth: 8);
        lcd.WriteCommand(0x11);
        lcd.WriteCommand(0x29);
        lcd.WriteCommand(0x2c);
        lcd.WriteData(0x00ff);
        lcd.WriteCommand(0x2c);
        lcd.WriteData(0x0000);
        lcd.WriteData(0x001f);
        var pixels = new uint[1];

        lcd.Render(pixels, 1, 1);

        Assert.Equal(0xff0000ffu, pixels[0]);
    }

    [Fact]
    public void CheckpointBetweenAPixelsTwoTransfersResumesThePixel()
    {
        Gpl951xx machine = SyntheticMachine.Create();
        machine.ConfigureDisplay(320, 240, externalLcd: true, lcdBusWidth: 8);
        Command(machine, 0x11);
        Command(machine, 0x29);
        Command(machine, 0x2c);
        Data(machine, 0x00f8);
        byte[] checkpoint = machine.CreateCheckpoint();
        // A machine configured for the board, as hosts do before restoring.
        Gpl951xx restored = SyntheticMachine.Create();
        restored.ConfigureDisplay(320, 240, externalLcd: true, lcdBusWidth: 8);

        Assert.True(restored.TryRestoreCheckpoint(checkpoint, out string? error), error);

        Assert.Equal(8, restored.LcdBusWidth);
        Assert.True(checkpoint.AsSpan().SequenceEqual(restored.CreateCheckpoint()));
        Data(restored, 0xf800);
        restored.Render();
        Assert.Equal(0xffff0000u, restored.Pixels[0]);
    }

    [Fact]
    public void OlderCheckpointRestoresWithNoHalfSentPixelWhateverTheDestinationHeld()
    {
        Gpl951xx source = SyntheticMachine.Create();
        source.ConfigureDisplay(320, 240, externalLcd: true, lcdBusWidth: 8);
        Command(source, 0x11);
        Command(source, 0x29);
        Command(source, 0x2c);
        byte[] legacy = VersionSix(source.CreateCheckpoint());
        // One destination is idle; the other has sent half of a pixel.
        Gpl951xx idle = SyntheticMachine.Create();
        idle.ConfigureDisplay(320, 240, externalLcd: true, lcdBusWidth: 8);
        Gpl951xx halfway = SyntheticMachine.Create();
        halfway.ConfigureDisplay(320, 240, externalLcd: true, lcdBusWidth: 8);
        Command(halfway, 0x2c);
        Data(halfway, 0x00ff);

        Assert.True(idle.TryRestoreCheckpoint(legacy, out string? idleError), idleError);
        Assert.True(halfway.TryRestoreCheckpoint(legacy, out string? halfwayError), halfwayError);

        Assert.True(idle.CreateCheckpoint().AsSpan().SequenceEqual(halfway.CreateCheckpoint()));
        Data(halfway, 0x00f8);
        Data(halfway, 0x0000);
        halfway.Render();
        Assert.Equal(0xffff0000u, halfway.Pixels[0]);
    }

    // Version 7 appends the bus width, a half-sent flag and its byte: six bytes;
    // version 8 then an empty microphone FIFO: one byte.
    private static byte[] VersionSix(byte[] current)
    {
        ReadOnlySpan<byte> payload = current.AsSpan(Gpl951xx.CheckpointHeaderSize,
            current.Length - Gpl951xx.CheckpointHeaderSize - 7);
        var legacy = new byte[Gpl951xx.CheckpointHeaderSize + payload.Length];
        current.AsSpan(0, Gpl951xx.CheckpointHeaderSize).CopyTo(legacy);
        payload.CopyTo(legacy.AsSpan(Gpl951xx.CheckpointHeaderSize));
        BinaryPrimitives.WriteUInt32LittleEndian(legacy.AsSpan(8), 6);
        BinaryPrimitives.WriteUInt64LittleEndian(legacy.AsSpan(28), (ulong)payload.Length);
        BinaryPrimitives.WriteUInt64LittleEndian(legacy.AsSpan(36), PersistenceHash.Compute(payload));
        return legacy;
    }

    [Fact]
    public void CheckpointRestoresTheSavedBusWidth()
    {
        Gpl951xx machine = SyntheticMachine.Create();
        machine.ConfigureDisplay(320, 240, externalLcd: true, lcdBusWidth: 8);
        byte[] checkpoint = machine.CreateCheckpoint();
        Gpl951xx restored = SyntheticMachine.Create();

        Assert.True(restored.TryRestoreCheckpoint(checkpoint, out string? error), error);

        Assert.Equal(8, restored.LcdBusWidth);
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

    private static void Command(Gpl951xx machine, ushort command)
    {
        machine.Bus.Write(0x705b, command);
        machine.Bus.Write(0x7050, 0x81);
    }

    private static void Data(Gpl951xx machine, ushort data)
    {
        machine.Bus.Write(0x705b, data);
        machine.Bus.Write(0x7050, 0xa1);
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
