// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.Security.Cryptography;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Storage;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Core.Tests.Peripherals.Video;

/// <summary>
/// P_HB_Ctrl on both chips: a guest interrupt handler recolours a one-colour picture
/// where the PPU stops.
/// </summary>
public sealed class HorizontalBlankTests
{
    private const uint Control = 0x7073;
    private const uint InterruptEnable = 0x7062;
    private const uint InterruptStatus = 0x7063;
    private const uint Color = 0x7303;
    private const uint Program = 0x3000;
    private const uint Handler = 0x3100;
    private const uint Stops = 0x100;
    private const uint NewColor = 0x101;
    private const uint Passes = 0x102;
    private const ushort Flag = 0x4000;
    private const ushort Red = 0x7c00;
    private const ushort Green = 0x03e0;
    private const uint RedPixel = 0xffff0000;
    private const uint GreenPixel = 0xff00ff00;

    // idle: r1 = 0x5005; [0x780c] = r1 (WAIT); jmp idle
    private static readonly ushort[] Idle = [0x9309, 0x5005, 0xd311, 0x780c, 0xee45];

    // r3 = [Stops]; r3 += 1; [Stops] = r3; r3 = [NewColor]; [Color] = r3
    private static readonly ushort[] Recolor =
        [0x9711, (ushort)Stops, 0x0641, 0xd713, (ushort)Stops, 0x9711, (ushort)NewColor, 0xd713, (ushort)Color];

    // r3 = Flag; [InterruptStatus] = r3; reti
    private static readonly ushort[] Acknowledge = [0x970b, Flag, 0xd713, (ushort)InterruptStatus, 0x9a98];

    // r3 = [Control]; r3 += 16; [Control] = r3
    private static readonly ushort[] NextLine = [0x9711, (ushort)Control, 0x0650, 0xd713, (ushort)Control];

    private static IMachine Machine(bool gpl951, ushort[]? handler = null, ushort[]? program = null)
    {
        IMachine machine;
        if (gpl951)
        {
            machine = SyntheticMachine.Create();
            machine.Cpu.VectorBase = 0x110;
            Write(machine, 0x11d, (ushort)Handler); // IRQ5
        }
        else
        {
            var image = new byte[528];
            "PGandnandn"u8.CopyTo(image);
            BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(20), 0x300);
            BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(24), 1);
            machine = new Gpl162xx(image);
            Load(machine, 0x6ffa, [0xfe80, (ushort)Handler]); // IRQ5
        }
        Load(machine, Program, program ?? Idle);
        Load(machine, Handler, handler ?? [.. Recolor, .. Acknowledge]);
        // The first page repeats tile 1, whose pixels all have colour 3.
        Load(machine, 0x1000, Enumerable.Repeat((ushort)1, 0x800).ToArray());
        Load(machine, 8, Enumerable.Repeat((ushort)0xffff, 8).ToArray());
        Write(machine, 0x707f, 0x42);
        Write(machine, 0x7013, 10);
        Write(machine, 0x7014, 0x1000);
        Write(machine, Color, Red);
        Write(machine, NewColor, Green);
        Write(machine, InterruptEnable, Flag);
        machine.Cpu.State.Registers[0] = 0x6000;
        machine.Cpu.State.EnableIrq = 1;
        machine.Cpu.SetProgramCounter(Program);
        return machine;
    }

    private static void Write(IMachine machine, uint address, ushort value)
    {
        if (machine is Gpl951xx gpl951)
        {
            gpl951.Bus.Write(address, value);
        }
        else
        {
            ((Gpl162xx)machine).Write(address, value);
        }
    }

    private static void Load(IMachine machine, uint address, ushort[] words)
    {
        foreach (ushort word in words)
        {
            Write(machine, address++, word);
        }
    }

    // Frames hold one field on the GPL951xx and two on the GPL162xx.
    private static int Fields(bool gpl951) => gpl951 ? 1 : 2;

    /// <summary>When the first field reaches a line: a 128-line panel, or a 262-line field that starts with 22 blank lines.</summary>
    private static ulong StopTime(bool gpl951, uint line)
    {
        return gpl951 ? Gpl951xx.FrameCycles * 9 / 10 * line / 128 : 1_600_000ul * (22 + line) / 262;
    }

    private static uint[] Rows(IMachine machine)
    {
        return Enumerable.Range(0, machine.PixelHeight).Select(y => machine.Pixels[y * machine.PixelWidth]).ToArray();
    }

    private static uint[] Split(IMachine machine, int line, uint above, uint below)
    {
        return Enumerable.Range(0, machine.PixelHeight).Select(y => y < line ? above : below).ToArray();
    }

    /// <summary>Restores the upper colour in every vertical blank, as firmware does, by running a field at a time.</summary>
    private static void RunLastField(IMachine machine)
    {
        ulong frame = machine.Frames;
        if (machine is Gpl162xx chip)
        {
            long blanks = chip.VerticalBlanks;
            while (chip.VerticalBlanks == blanks)
            {
                chip.StepInstruction();
            }
        }
        Write(machine, Color, Red);
        while (machine.Frames == frame)
        {
            machine.StepInstruction();
        }
    }

    [Theory]
    [InlineData(true, 40)]
    [InlineData(false, 40)]
    [InlineData(true, 1)]
    [InlineData(false, 1)]
    [InlineData(true, 127)]
    [InlineData(false, 239)]
    public void TheInterruptChangesThePictureFromItsLineOn(bool gpl951, int line)
    {
        IMachine machine = Machine(gpl951);
        Write(machine, Control, (ushort)(0x8000 | line));

        for (int frame = 1; frame <= 3; frame++)
        {
            RunLastField(machine);
            Assert.Equal(Split(machine, line, RedPixel, GreenPixel), Rows(machine));
            Assert.Equal(frame * Fields(gpl951), machine.Peek(Stops));
        }

        // Drawing the finished frame again shows the same picture.
        machine.Render();
        Assert.Equal(Split(machine, line, RedPixel, GreenPixel), Rows(machine));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AHandlerCanMoveTheLineDownTheSamePicture(bool gpl951)
    {
        IMachine machine = Machine(gpl951, [.. Recolor, .. NextLine, .. Acknowledge]);
        Write(machine, Control, 0x8000 | 16);
        if (!gpl951)
        {
            // Past the last line, so that the first field raises none.
            Write(machine, Control, 0x8000 | 0x3f0);
        }
        ulong frame = machine.Frames;
        if (machine is Gpl162xx chip)
        {
            while (chip.VerticalBlanks == 0)
            {
                chip.StepInstruction();
            }
            chip.Write(Control, 0x8000 | 16);
        }
        while (machine.Frames == frame)
        {
            machine.StepInstruction();
        }

        // The first stop recolours the rest, and every later one finds the line 16 further.
        int lines = machine.PixelHeight;
        Assert.Equal((lines - 1) / 16, machine.Peek(Stops));
        Assert.Equal(Split(machine, 16, RedPixel, GreenPixel), Rows(machine));
    }

    [Theory]
    [InlineData(true, 0x8000, 0x0000, 0)] // The flag needs no enabled interrupt.
    [InlineData(false, 0x8000, 0x0000, 0)]
    [InlineData(true, 0x0000, 0x4000, 0)] // Switched off.
    [InlineData(false, 0x0000, 0x4000, 0)]
    [InlineData(true, 0x8000, 0x4000, 400)] // Below the picture.
    [InlineData(false, 0x8000, 0x4000, 400)]
    public void OtherSettingsLeaveThePictureAlone(bool gpl951, int control, int enable, int belowBy)
    {
        IMachine machine = Machine(gpl951);
        Write(machine, InterruptEnable, (ushort)enable);
        Write(machine, Control, (ushort)(control | (60 + belowBy)));
        machine.RunFrame();

        bool stops = control != 0 && belowBy == 0;
        Assert.Equal(stops ? Flag : 0, machine.Peek(InterruptStatus) & Flag);
        Assert.Equal(0, machine.Peek(Stops));
        Assert.All(Rows(machine), row => Assert.Equal(RedPixel, row));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALineThatHasPassedWaitsForTheNextField(bool gpl951)
    {
        // A jump to itself, so that steps are short and no other edge falls between the line and the write.
        IMachine machine = Machine(gpl951, program: [0xee41]);
        ulong passed = StopTime(gpl951, 20) + 10;
        while (machine.Cycles < passed)
        {
            machine.StepInstruction();
        }

        Write(machine, Control, 0x8000 | 20);
        Assert.Equal(0, machine.Peek(InterruptStatus) & Flag);
        machine.RunFrame();

        Assert.Equal(Fields(gpl951) - 1, machine.Peek(Stops));
        machine.RunFrame();
        Assert.Equal((Fields(gpl951) * 2) - 1, machine.Peek(Stops));
    }

    /// <summary>The PPU stop arrives at every cycle before, during and after a short program that uses WAIT.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NoStopIsLostWhereverItFallsInTheProgram(bool gpl951)
    {
        // loop: WAIT; r2 = [Passes]; r2 += 1; [Passes] = r2; jmp loop
        ushort[] program =
            [0x9309, 0x5005, 0xd311, 0x780c, 0x9511, (ushort)Passes, 0x0441, 0xd512, (ushort)Passes, 0xee4a];
        const int line = 30;
        ulong stop = StopTime(gpl951, line);
        for (ulong before = 1; before <= 100; before++)
        {
            IMachine Prepared()
            {
                IMachine machine = Machine(gpl951, program: program);
                if (machine is Gpl951xx spi)
                {
                    spi.Advance(stop - before);
                }
                else
                {
                    machine.Cpu.PendingCycles = (long)(stop - before);
                }
                Write(machine, Control, 0x8000 | line);
                return machine;
            }

            IMachine running = Prepared();
            IMachine stepped = Prepared();
            for (int frame = 1; frame <= 2; frame++)
            {
                running.RunFrame();
                ulong start = stepped.Frames;
                while (stepped.Frames == start)
                {
                    stepped.StepInstruction();
                }
                Assert.Equal(stepped.CreateDiagnosticState(), running.CreateDiagnosticState());
                Assert.Equal(stepped.Pixels, running.Pixels);
                int stops = frame * Fields(gpl951);
                Assert.Equal(stops, running.Peek(Stops));
                // The first stop may come before or during the WAIT instead of ending it.
                Assert.InRange(running.Peek(Passes), stops - 1, stops);
            }
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARestoredMachineDrawsTheSamePictures(bool gpl951)
    {
        IMachine source = Machine(gpl951);
        Write(source, Control, 0x8000 | 50);
        RunLastField(source);
        // Part way through a frame whose upper lines a stop has already drawn.
        IMachine restored = Machine(gpl951);
        Write(restored, Control, 0x8000 | 90);
        ulong late = gpl951 ? Gpl951xx.FrameCycles * 85 / 100 : 1_600_000 * 185 / 100;
        while (restored.Cycles < late)
        {
            restored.StepInstruction();
        }

        Assert.True(restored.TryRestoreCheckpoint(source.CreateCheckpoint(), out string? error), error);

        RunLastField(source);
        RunLastField(restored);
        Assert.Equal(Split(source, 50, RedPixel, GreenPixel), Rows(restored));
        Assert.Equal(source.CreateCheckpoint(), restored.CreateCheckpoint());
    }

    /// <summary>The colour of the lines a stop has drawn is gone from the registers when the checkpoint is taken.</summary>
    [Theory]
    [InlineData(true, 0)]
    [InlineData(true, 90)]
    [InlineData(false, 0)]
    public void ACheckpointInsideAFrameKeepsTheLinesDrawnSoFar(bool gpl951, int rotation)
    {
        // A jump to itself, so that steps are short.
        IMachine source = Machine(gpl951, program: [0xee41]);
        IMachine restored = Machine(gpl951, program: [0xee41]);
        if (source is Gpl951xx turned)
        {
            turned.DisplayRotation = rotation;
        }
        Write(source, Control, 0x8000 | 50);
        ulong frame = source.Frames;
        ulong stopped = StopTime(gpl951, 50) + (gpl951 ? 0 : 1_600_000ul);
        while (source.Cycles < stopped - 1000)
        {
            source.StepInstruction();
        }
        Write(source, Color, Red);
        while (source.Cycles < stopped + 1000)
        {
            source.StepInstruction();
        }
        Assert.Equal(Green, source.Peek(Color));

        Assert.True(restored.TryRestoreCheckpoint(source.CreateCheckpoint(), out string? error), error);
        // Hosts configure the board after restoring.
        if (restored is Gpl951xx board)
        {
            board.DisplayRotation = rotation;
        }
        while (source.Frames == frame)
        {
            source.StepInstruction();
            restored.StepInstruction();
        }

        Assert.Contains(RedPixel, source.Pixels);
        Assert.Contains(GreenPixel, source.Pixels);
        Assert.Equal(source.Pixels, restored.Pixels);
        Assert.Equal(source.CreateCheckpoint(), restored.CreateCheckpoint());
    }

    /// <summary>The largest checkpoint: the whole turned picture, and nearly all of the next one drawn by a late stop.</summary>
    [Fact]
    public void TheLargestTurnedPictureFitsInACheckpoint()
    {
        var source = (Gpl951xx)Machine(gpl951: true, program: [0xee41]);
        source.ConfigureDisplay(640, 480);
        source.DisplayRotation = 90;
        Write(source, Control, 0x8000 | 479);
        while (source.Peek(Color) != Green)
        {
            source.StepInstruction();
        }
        byte[] checkpoint = source.CreateCheckpoint();
        Assert.InRange(checkpoint.Length, 2 * 640 * 479 * sizeof(uint), Gpl951xx.MaximumCheckpointSize);
        var flash = new byte[0x100000];
        byte[] save = SaveContainer.Encode(flash, flash, new byte[264], checkpoint, hostSeconds: null, SHA256.HashData(flash), bootIdentity: 0);
        Assert.Equal(checkpoint, SaveContainer.Read(save, flash).Checkpoint);
        var restored = (Gpl951xx)Machine(gpl951: true, program: [0xee41]);

        Assert.True(restored.TryRestoreCheckpoint(checkpoint, out string? error), error);
        restored.DisplayRotation = 90;
        source.RunFrame();
        restored.RunFrame();

        Assert.Contains(RedPixel, source.Pixels);
        Assert.Contains(GreenPixel, source.Pixels);
        Assert.Equal(source.Pixels, restored.Pixels);
        Assert.Equal(source.CreateCheckpoint(), restored.CreateCheckpoint());
    }

    /// <summary>A stop is neither lost nor repeated by a checkpoint and restore at any instruction around it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACheckpointAroundAStopRaisesItOnce(bool gpl951)
    {
        // A jump to itself, so that a checkpoint can fall within a few cycles of the stop.
        IMachine source = Machine(gpl951, program: [0xee41]);
        Write(source, Control, 0x8000 | 50);
        ulong stop = StopTime(gpl951, 50);
        while (source.Cycles < stop - 100)
        {
            source.StepInstruction();
        }
        while (source.Cycles < stop + 200)
        {
            IMachine restored = Machine(gpl951, program: [0xee41]);
            Assert.True(restored.TryRestoreCheckpoint(source.CreateCheckpoint(), out string? error), error);
            restored.RunFrame();
            Assert.Equal(Fields(gpl951), restored.Peek(Stops));
            source.StepInstruction();
        }
    }
}
