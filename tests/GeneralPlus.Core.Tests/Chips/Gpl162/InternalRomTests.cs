// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.Security.Cryptography;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Storage;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

public sealed class InternalRomTests
{
    private const uint BootAreaSize = 0x7816;
    private const uint StepSizes = 0x9000;
    private const uint Routine = 0xa000;

    /// <summary>A ROM of 0x4321 words with a routine that sets R3, which starts at 0xf800.</summary>
    private static Gpl162xx Chip(bool showsInternalRom = true)
    {
        var image = new byte[1 << 20];
        for (int word = 0x8000; word < 0x10000; word++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2 * word), 0x4321);
        }
        ReadOnlySpan<ushort> routine = [0x970b, 1, 0xee41]; // r3 = 1; jump to self
        for (int i = 0; i < routine.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2 * ((int)Routine + i)), routine[i]);
        }
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2 * 0xf800), 0xee41); // jump to self
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2 * 0xfff7), 0xf800);
        var chip = new Gpl162xx(image, CartridgeFormat.Rom);
        if (showsInternalRom)
        {
            chip.ShowInternalRom();
        }
        return chip;
    }

    [Theory]
    [InlineData(0, 0xf800)]
    [InlineData(1, 0xf000)]
    [InlineData(2, 0xe800)]
    [InlineData(3, 0xe000)]
    [InlineData(4, 0xd800)]
    [InlineData(5, 0xd000)]
    [InlineData(6, 0xc000)]
    [InlineData(7, 0x8000)]
    public void TheExternalRomShowsFromTheSelectedAddress(ushort size, uint start)
    {
        Gpl162xx chip = Chip();
        chip.Write(BootAreaSize, 7);
        chip.Write(BootAreaSize, size);

        for (uint address = 0x8000; address < 0x10000; address++)
        {
            Assert.Equal(chip.Read(address), chip.Peek(address));
            Assert.Equal(address >= start, chip.Read(address) == chip.Read(0x20000 + address));
        }
    }

    [Fact]
    public void ABoardThatStartsFromExternalMemoryAlwaysSeesIt()
    {
        Gpl162xx chip = Chip(showsInternalRom: false);
        chip.Write(BootAreaSize, 1);
        Assert.Equal(0x4321, chip.Read(StepSizes));
    }

    /// <summary>Values a guest finds in the decoder's tables, one for each of them.</summary>
    [Theory]
    [InlineData(0x8aa1, 52)]
    [InlineData(0x8aa9, 29400)]
    [InlineData(0x9000, 1)]
    [InlineData(0x901f, 23170)]
    [InlineData(0x902a, 2)]
    [InlineData(0x9032, 10)]
    [InlineData(0x903a, 44)]
    [InlineData(0x903b, 18095)]
    [InlineData(0x95be, 5793)]
    [InlineData(0x95c0, 23170)]
    [InlineData(0x95c1, 0)]
    public void TheSpeechDecodersTablesAreAtTheirAddresses(uint address, ushort value)
    {
        Assert.Equal(value, Chip().Read(address));
    }

    /// <summary>Pins every word, so that another scale or way of rounding cannot change the sound unnoticed.</summary>
    [Fact]
    public void TheTablesKeepEveryWord()
    {
        Gpl162xx chip = Chip();
        var tables = new byte[2 * (0x95c1 - 0x8aa1)];
        for (int i = 0; i < tables.Length / 2; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(tables.AsSpan(2 * i), chip.Read(0x8aa1 + (uint)i));
        }
        Assert.Equal("AEB243F10770CEC2", Convert.ToHexString(SHA256.HashData(tables))[..16]);
    }

    [Fact]
    public void ResetShowsTheSmallestBootAreaAgain()
    {
        Gpl162xx chip = Chip();
        byte[] fresh = chip.CreateDiagnosticState();
        chip.Write(BootAreaSize, 7);
        Assert.Equal(0x4321, chip.Read(StepSizes));

        chip.Reset();

        Assert.Equal(1, chip.Read(StepSizes));
        Assert.Equal(fresh, chip.CreateDiagnosticState());
    }

    [Theory]
    [InlineData(0, 7)]
    [InlineData(7, 0)]
    public void ACheckpointBringsItsBootAreaIntoARunningMachine(ushort saved, ushort running)
    {
        Gpl162xx source = Chip();
        source.Write(BootAreaSize, saved);
        source.RunFrame();
        Gpl162xx chip = Chip();
        chip.Write(BootAreaSize, running);

        Assert.True(chip.TryRestoreCheckpoint(source.CreateCheckpoint(), out string? error), error);

        Assert.Equal(source.Read(StepSizes), chip.Read(StepSizes));
        chip.RunFrame();
        source.RunFrame();
        Assert.Equal(source.CreateCheckpoint(), chip.CreateCheckpoint());
    }

    /// <summary>Code decoded from one memory must not run once the other shows there.</summary>
    [Fact]
    public void CodeFollowsTheMemoryThatShows()
    {
        Gpl162xx chip = Chip();
        chip.Write(BootAreaSize, 7);
        Assert.Equal(1u, RunRoutine(chip));

        chip.Write(BootAreaSize, 0);
        Assert.Equal(0u, RunRoutine(chip));

        chip.Write(BootAreaSize, 7);
        Assert.Equal(1u, RunRoutine(chip));
    }

    [Fact]
    public void ConnectingTheBootModePinsDropsDecodedCode()
    {
        Gpl162xx chip = Chip(showsInternalRom: false);
        Assert.Equal(1u, RunRoutine(chip));

        chip.ShowInternalRom();

        Assert.Equal(0u, RunRoutine(chip));
    }

    private static uint RunRoutine(Gpl162xx chip)
    {
        chip.Cpu.State.Registers[3] = 0;
        chip.Cpu.SetProgramCounter(Routine);
        chip.RunFrame();
        return chip.Cpu.State.Registers[3];
    }
}
