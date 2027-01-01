// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Storage;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

public sealed class RomAddressPinTests
{
    private const int BlockSize = 512 * 1024;
    private const int BlockWords = BlockSize / 2;
    private const int Blocks = 64;
    private const uint AddressControl = 0x7841;
    private const uint PortDBuffer = 0x7879;
    private const uint PortDDirection = 0x787a;
    private const uint PortDAttribute = 0x787b;
    private const uint Routine = 0x9100;
    private const int MoveRoutine = 0x9200;
    private const uint ExternalStart = 0x20000;
    private const int Marker = 0x10000;

    /// <summary>A ROM whose every block holds its own number, in data and in code that loads it, plus one, into R1.</summary>
    private static Gpl162xx Chip()
    {
        var image = new byte[Blocks * BlockSize];
        for (int block = 0; block < Blocks; block++)
        {
            Span<byte> part = image.AsSpan(block * BlockSize, BlockSize);
            Put(part, 0xfff7, 0x9000);
            Put(part, 0x9000, 0xee41); // jump to self
            Put(part, (int)Routine, 0x9309); // r1 = block + 1
            Put(part, (int)Routine + 1, (ushort)(block + 1));
            Put(part, (int)Routine + 2, 0xee41);
            Put(part, Marker, (ushort)(0x1000 + block));
        }
        var chip = new Gpl162xx(image, CartridgeFormat.Rom);
        chip.ConnectRomAddressPins();
        return chip;
    }

    private static void Put(Span<byte> part, int word, ushort value)
        => BinaryPrimitives.WriteUInt16LittleEndian(part[(2 * word)..], value);

    /// <summary>The block that external memory shows in place of the given one.</summary>
    private static int Shown(Gpl162xx chip, int block)
        => chip.Read(ExternalStart + (uint)((block * BlockWords) + Marker)) - 0x1000;

    /// <summary>Leaves the low lines to the address and drives the others, D10 for A18 to D15 for A23.</summary>
    private static void Select(Gpl162xx chip, int addressLines, int block)
    {
        chip.Write(PortDAttribute, 0xfc00);
        chip.Write(PortDDirection, 0xfc00);
        chip.Write(PortDBuffer, (ushort)(block << 10));
        chip.Write(AddressControl, (ushort)(((1 << addressLines) - 1) << 3));
    }

    [Fact]
    public void TheLinesCarryTheAddressAfterReset()
    {
        Gpl162xx chip = Chip();
        Assert.Equal(0, Shown(chip, 0));
        Assert.Equal(5, Shown(chip, 5));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(4)]
    public void LinesTakenOverAsPinsPlaceTheWindowInTheRom(int addressLines)
    {
        Gpl162xx chip = Chip();
        int size = 1 << addressLines;
        foreach (int start in new[] { 48, 16, 0 })
        {
            Select(chip, addressLines, start);

            Assert.Equal(start, Shown(chip, 0));
            Assert.Equal(start + size - 1, Shown(chip, size - 1));
            Assert.Equal(start, Shown(chip, size)); // The lines above no longer follow the address.
            Assert.Equal(start + 1, chip.Read(Routine + 1)); // So does the part below external memory.
        }
    }

    [Fact]
    public void ALineTheChipDoesNotDriveFollowsThePullOfTheInput()
    {
        Gpl162xx chip = Chip();
        Select(chip, 0, 63);
        Assert.Equal(63, Shown(chip, 0));
        chip.Write(PortDAttribute, 0x8000);
        chip.Write(PortDDirection, 0x8000);
        Assert.Equal(63, Shown(chip, 0));
        chip.Write(PortDAttribute, 0xf800); // All but the lowest float.
        Assert.Equal(33, Shown(chip, 0));
        chip.Write(PortDBuffer, 0x8000);
        Assert.Equal(32, Shown(chip, 0));
    }

    [Fact]
    public void CodeDecodedFromAnotherPlaceIsNotReused()
    {
        Gpl162xx chip = Chip();
        foreach (int block in new[] { 0, 40, 7, 40, 0 })
        {
            Select(chip, 0, block);
            chip.Cpu.SetProgramCounter(Routine);
            chip.RunFrame();
            Assert.Equal((uint)block + 1, chip.Cpu.State.Registers[1]);
        }
    }

    /// <summary>
    /// A chip about to run code of block 5 that shows the start of the ROM in its place, then
    /// goes on in the words after the write: it loads R2 and jumps to block 0's code, which loads
    /// what its own ROM holds there into R3. A blank interrupt comes after the given cycles.
    /// </summary>
    private static Gpl162xx Mover(int cyclesToBlank, int routine = MoveRoutine)
    {
        const int VerticalBlank = 1_600_000;
        var image = new byte[Blocks * BlockSize];
        for (int block = 0; block < Blocks; block += 5)
        {
            Span<byte> part = image.AsSpan(block * BlockSize, BlockSize);
            Put(part, 0xfff7, 0x9000);
            Put(part, 0x9000, 0xee41); // jump to self
            Put(part, 0xfffd, 0x9400);
            // The handler: r4 = 1; [0x7063] = r4; reti
            Load(part, 0x9400, [0x990c, 1, 0xd914, 0x7063, 0x9a98]);
        }
        Span<byte> menu = image.AsSpan(0, BlockSize);
        Load(menu, routine, [0x7777, 0x7777, 0x7777, 0x7777, 0x7777, 0x7777, 0x7777, 0x7777]);
        Load(menu, 0x9300, [0x9711, (ushort)(routine + 5), 0xee41]); // r3 = [routine + 5]; jump to self
        // r1 = 0x01f8; [0x7841] = r1; r2 = 0x1234; goto 0x9300
        Load(image.AsSpan(5 * BlockSize, BlockSize), routine,
            [0x9309, 0x01f8, 0xd311, (ushort)AddressControl, 0x9509, 0x1234, 0xfe80, 0x9300]);
        var chip = new Gpl162xx(image, CartridgeFormat.Rom);
        chip.ConnectRomAddressPins();
        Select(chip, 0, 5);
        chip.Write(0x7062, 1);
        chip.Cpu.State.Registers[0] = 0x6000;
        chip.Cpu.State.EnableIrq = 1;
        chip.Cpu.PendingCycles = VerticalBlank - cyclesToBlank;
        chip.Cpu.SetProgramCounter((uint)routine);
        return chip;
    }

    private static void Load(Span<byte> part, int address, ushort[] words)
    {
        foreach (ushort word in words)
        {
            Put(part, address++, word);
        }
    }

    private static void AssertMoved(Gpl162xx chip)
    {
        Assert.Equal(0x1234u, chip.Cpu.State.Registers[2]);
        Assert.Equal(0x7777u, chip.Cpu.State.Registers[3]);
    }

    // The routine's jump lies in the line of its write, or in the next.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(7)]
    public void CodeThatMovesTheRomAwayFinishesFromTheCache(int alignment)
    {
        for (int cycles = 1; cycles <= 60; cycles++)
        {
            Gpl162xx running = Mover(cycles, MoveRoutine + alignment);
            Gpl162xx stepped = Mover(cycles, MoveRoutine + alignment);
            running.RunFrame();
            while (stepped.Frames == 0)
            {
                stepped.StepInstruction();
            }
            AssertMoved(running);
            Assert.Equal(stepped.CreateDiagnosticState(), running.CreateDiagnosticState());
        }
    }

    [Fact]
    public void CodeThatMovesTheRomTwiceStillFinishesFromTheCache()
    {
        var image = new byte[Blocks * BlockSize];
        Load(image, 0x9300, [0xee41]); // jump to self
        // r1 = 8; [0x7841] = r1; r1 = 0x01f8; [0x7841] = r1; r2 = 0x1234; goto 0x9300
        Load(image.AsSpan(5 * BlockSize, BlockSize), MoveRoutine,
            [0x9309, 8, 0xd311, (ushort)AddressControl, 0x9309, 0x01f8, 0xd311, (ushort)AddressControl,
                0x9509, 0x1234, 0xfe80, 0x9300]);
        var chip = new Gpl162xx(image, CartridgeFormat.Rom);
        chip.ConnectRomAddressPins();
        Select(chip, 0, 5);
        chip.Cpu.SetProgramCounter(MoveRoutine);

        chip.RunFrame();

        Assert.Equal(0x1234u, chip.Cpu.State.Registers[2]);
        Assert.Equal(0x9300u, chip.Cpu.ProgramCounter);
        Assert.Equal(0, chip.Read(MoveRoutine));
    }

    [Fact]
    public void OnlyTheCpusFetchesSeeTheCache()
    {
        const int Kept = MoveRoutine + 5; // 0x1234 in the code that moves the ROM, 0x7777 in the ROM it shows then.
        Gpl162xx chip = Mover(1000);
        chip.StepInstruction();
        chip.StepInstruction();
        byte[] checkpoint = chip.CreateCheckpoint();
        Gpl162xx restored = Mover(1);
        Assert.True(restored.TryRestoreCheckpoint(checkpoint, out string? error), error);

        foreach (Gpl162xx machine in new[] { chip, restored })
        {
            Assert.Equal(0x1234, machine.PeekInstruction(Kept));
            Assert.Equal(0x7777, machine.Peek(Kept));
            Assert.Equal(0x7777, machine.Read(Kept));
            Assert.Equal(0x7777, CopyByDma(machine, Kept));

            machine.RunFrame();

            AssertMoved(machine);
            Assert.Equal(0x7777, machine.PeekInstruction(Kept));
        }
    }

    [Fact]
    public void AResetForgetsTheCache()
    {
        Gpl162xx chip = Mover(1000);
        chip.StepInstruction();
        chip.StepInstruction();
        chip.Reset();
        Assert.Equal(0x7777, chip.PeekInstruction(MoveRoutine + 5));
    }

    private static ushort CopyByDma(Gpl162xx chip, uint source)
    {
        const ushort Target = 0x1000;
        chip.Write(0x7a81, (ushort)source);
        chip.Write(0x7a84, 2);
        chip.Write(0x7a82, Target);
        chip.Write(0x7a85, 0);
        chip.Write(0x7a83, 1);
        chip.Write(0x7a80, 0x0089);
        return chip.Read(Target);
    }

    [Fact]
    public void ACheckpointInsideTheCacheLineGoesOnInIt()
    {
        for (int steps = 1; steps <= 5; steps++)
        {
            Gpl162xx saved = Mover(1000);
            for (int step = 0; step < steps; step++)
            {
                saved.StepInstruction();
            }
            byte[] checkpoint = saved.CreateCheckpoint();
            Gpl162xx restored = Mover(1);
            restored.RunFrame();

            Assert.True(restored.TryRestoreCheckpoint(checkpoint, out string? error), error);
            Assert.Equal(checkpoint, restored.CreateCheckpoint());
            restored.RunFrame();
            saved.RunFrame();
            AssertMoved(restored);
            Assert.Equal(saved.CreateCheckpoint(), restored.CreateCheckpoint());
        }
    }

    [Fact]
    public void ResetShowsTheStartOfTheRom()
    {
        Gpl162xx chip = Chip();
        Select(chip, 1, 20);
        chip.Reset();
        Assert.Equal(0, Shown(chip, 0));
        Assert.Equal(9, Shown(chip, 9));
        Assert.Equal(Chip().CreateCheckpoint(), chip.CreateCheckpoint());
    }

    [Fact]
    public void ACheckpointRestoresThePlaceOverARunningMachine()
    {
        Gpl162xx saved = Chip();
        Select(saved, 1, 20);
        saved.RunFrame();
        byte[] checkpoint = saved.CreateCheckpoint();
        Gpl162xx running = Chip();
        Select(running, 2, 40);
        running.RunFrame();

        Assert.False(running.TryRestoreCheckpoint(checkpoint[..^1], out _));
        Assert.Equal(40, Shown(running, 0));

        Assert.True(running.TryRestoreCheckpoint(checkpoint, out string? error), error);
        Assert.Equal(20, Shown(running, 0));
        Assert.Equal(21, Shown(running, 1));
        Assert.Equal(checkpoint, running.CreateCheckpoint());
    }

    [Fact]
    public void OnlyAParallelRomOfWholeBlocksHasSharedLines()
    {
        Assert.Throws<InvalidOperationException>(
            () => new Gpl162xx(new byte[BlockSize / 2], CartridgeFormat.Rom).ConnectRomAddressPins());
        var banked = new Gpl162xx(new byte[32 * BlockSize], CartridgeFormat.Rom);
        banked.ConnectRomBanks(new PortPin(3, 9));
        Assert.Throws<InvalidOperationException>(banked.ConnectRomAddressPins);
    }
}
