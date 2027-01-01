// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

/// <summary>A guest handler makes the picture red in the blank and green at a position of the TV picture.</summary>
public sealed class PositionInterruptTests
{
    private const uint PositionX = 0x7036;
    private const uint PositionY = 0x7037;
    private const uint InterruptEnable = 0x7062;
    private const uint InterruptStatus = 0x7063;
    private const uint LineStop = 0x7073;
    private const uint VideoControl = 0x707f;
    private const uint Color = 0x7303;
    private const uint Program = 0x3000;
    private const uint Handler = 0x3100;
    private const uint Hits = 0x100;
    private const uint UpperColor = 0x101;
    private const uint LowerColor = 0x102;
    private const uint Passes = 0x103;
    private const ushort BlankAndPosition = 0x0003;
    private const ushort PositionFlag = 0x0002;
    private const int FirstVisible = 19;
    private const int Field = 1_600_000;
    private const int FieldLines = 262;
    private const int BlankLines = 22;
    private const uint RedPixel = 0xffff0000;
    private const uint GreenPixel = 0xff00ff00;

    // A jump to itself.
    private static readonly ushort[] Spin = [0xee41];

    private static Gpl162xx Machine(int x, int y, ushort[]? program = null)
    {
        var image = new byte[528];
        "PGandnandn"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(20), 0x300);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(24), 1);
        var machine = new Gpl162xx(image);
        Load(machine, 0x6ffa, [0xfe80, (ushort)Handler]); // IRQ5
        Load(machine, Program, program ?? Spin);
        Load(machine, Handler,
        [
            0x9711, (ushort)InterruptStatus, // r3 = [InterruptStatus]
            0xd713, (ushort)InterruptStatus, // [InterruptStatus] = r3
            0xc642,                          // test r3, 2
            0x5e0a,                          // je blank
            0x9711, (ushort)Hits,            // r3 = [Hits]
            0x0641,                          // r3 += 1
            0xd713, (ushort)Hits,            // [Hits] = r3
            0x9711, (ushort)LowerColor,      // r3 = [LowerColor]
            0xd713, (ushort)Color,           // [Color] = r3
            0x9a98,                          // reti
            0x9711, (ushort)UpperColor,      // blank: r3 = [UpperColor]
            0xd713, (ushort)Color,           // [Color] = r3
            0x9a98,                          // reti
        ]);
        // The first page repeats tile 1, whose pixels all have colour 3.
        Load(machine, 0x1000, Enumerable.Repeat((ushort)1, 0x800).ToArray());
        Load(machine, 8, Enumerable.Repeat((ushort)0xffff, 8).ToArray());
        machine.Write(VideoControl, 0x42);
        machine.Write(0x7013, 10);
        machine.Write(0x7014, 0x1000);
        machine.Write(UpperColor, 0x7c00);
        machine.Write(LowerColor, 0x03e0);
        machine.Write(Color, 0x7c00);
        machine.Write(PositionX, (ushort)x);
        machine.Write(PositionY, (ushort)y);
        machine.Write(InterruptEnable, BlankAndPosition);
        machine.Cpu.State.Registers[0] = 0x6000;
        machine.Cpu.State.EnableIrq = 1;
        machine.Cpu.SetProgramCounter(Program);
        return machine;
    }

    private static void Load(Gpl162xx machine, uint address, ushort[] words)
    {
        foreach (ushort word in words)
        {
            machine.Write(address++, word);
        }
    }

    private static uint[] Rows(Gpl162xx machine)
        => Enumerable.Range(0, machine.PixelHeight).Select(y => machine.Pixels[y * machine.PixelWidth]).ToArray();

    private static uint[] Split(int line)
        => Enumerable.Range(0, 240).Select(y => y < line ? RedPixel : GreenPixel).ToArray();

    /// <summary>When the first field reaches a position, which counts its first visible line as 19.</summary>
    private static long HitTime(int x, int y)
        => Field * (((long)(y + BlankLines - FirstVisible) * 429) + x) / (FieldLines * 429);

    [Theory]
    [InlineData(1)]
    [InlineData(69)]
    [InlineData(239)]
    public void TheLinesBelowThePositionShowWhatTheHandlerSets(int firstLine)
    {
        // As firmware asks for a change from a line on: 18 lines further, near the end of the line before it.
        Gpl162xx machine = Machine(288, firstLine + 18);

        for (int frame = 1; frame <= 3; frame++)
        {
            machine.RunFrame();
            Assert.Equal(Split(firstLine), Rows(machine));
            Assert.Equal(2 * frame, machine.Peek(Hits));
        }

        // Drawing the finished frame again shows the same picture.
        machine.Render();
        Assert.Equal(Split(firstLine), Rows(machine));
    }

    [Theory]
    [InlineData(4)] // In the blank before the picture.
    [InlineData(260)] // The first lines of the field hold the last positions.
    public void APositionInTheBlankChangesTheWholePicture(int y)
    {
        Gpl162xx machine = Machine(0, y);
        machine.RunFrame();
        machine.RunFrame();

        Assert.Equal(Split(0), Rows(machine));
        Assert.Equal(4, machine.Peek(Hits));
    }

    [Theory]
    [InlineData(429, 100)]
    [InlineData(0, 262)]
    [InlineData(0x104, 0x320)]
    public void APositionOutsideTheFieldIsNeverReached(int x, int y)
    {
        Gpl162xx machine = Machine(x, y);
        machine.RunFrame();
        machine.RunFrame();

        Assert.Equal(0, machine.Peek(Hits));
        Assert.Equal(Split(240), Rows(machine));
    }

    [Fact]
    public void AnInterruptThatIsOffRaisesNoFlagAndDoesNotWaitToBeEnabled()
    {
        Gpl162xx machine = Machine(0, 100);
        machine.Write(InterruptEnable, 0x0001);
        long passed = HitTime(0, 100) + 1000;
        while (machine.Cpu.PendingCycles < passed)
        {
            machine.StepInstruction();
        }
        Assert.Equal(0, machine.Peek(InterruptStatus) & PositionFlag);

        machine.Write(InterruptEnable, BlankAndPosition);
        machine.RunFrame();

        // Only the second field's.
        Assert.Equal(1, machine.Peek(Hits));
    }

    [Theory]
    [InlineData(40, 90)]
    [InlineData(90, 40)]
    [InlineData(60, 60)]
    public void ThePictureCanAlsoStopBeforeALine(int firstLine, int stop)
    {
        Gpl162xx machine = Machine(288, firstLine + 18);
        machine.Write(LineStop, (ushort)(0x8000 | stop));
        machine.RunFrame();

        Assert.Equal(Split(firstLine), Rows(machine));
        Assert.Equal(2, machine.Peek(Hits));
    }

    /// <summary>The TV shows a finished buffer, which the PPU registers no longer change.</summary>
    [Fact]
    public void AFrameBufferIsNotSplit()
    {
        Gpl162xx machine = Machine(288, 100);
        machine.Write(VideoControl, 0xc2);
        machine.RunFrame();
        uint[] shown = Rows(machine);

        Assert.Equal(2, machine.Peek(Hits));
        Assert.All(shown, row => Assert.Equal(shown[0], row));
    }

    /// <summary>The position is reached at every cycle before, during and after a short program that uses WAIT.</summary>
    [Fact]
    public void NoHitIsLostWhereverItFallsInTheProgram()
    {
        // loop: r1 = 0x5005; [0x780c] = r1 (WAIT); r2 = [Passes]; r2 += 1; [Passes] = r2; jmp loop
        ushort[] program =
            [0x9309, 0x5005, 0xd311, 0x780c, 0x9511, (ushort)Passes, 0x0441, 0xd512, (ushort)Passes, 0xee4a];
        long hit = HitTime(288, 48);
        for (long before = 1; before <= 100; before++)
        {
            Gpl162xx Prepared()
            {
                Gpl162xx machine = Machine(0, 0x3ff, program);
                machine.Cpu.PendingCycles = hit - before;
                machine.Write(PositionX, 288);
                machine.Write(PositionY, 48);
                return machine;
            }

            Gpl162xx running = Prepared();
            Gpl162xx stepped = Prepared();
            running.RunFrame();
            while (stepped.Frames == 0)
            {
                stepped.StepInstruction();
            }

            Assert.Equal(stepped.CreateDiagnosticState(), running.CreateDiagnosticState());
            Assert.Equal(stepped.Pixels, running.Pixels);
            Assert.Equal(2, running.Peek(Hits));
            Assert.Equal(Split(30), Rows(running));
        }
    }

    /// <summary>Firmware changes the size of the picture and back after a hit has drawn the upper lines.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ACheckpointBetweenChangesOfSizeLeavesThePictureAlone(bool capture, bool restore)
    {
        Gpl162xx machine = Machine(288, 68);
        machine.RunFrame();
        long after = (3 * Field) + HitTime(288, 68) + 1000;
        while (machine.Cpu.PendingCycles < after)
        {
            machine.StepInstruction();
        }

        machine.Write(VideoControl, 0x52);
        uint[] shown = [.. machine.Pixels];
        byte[] checkpoint = capture ? machine.CreateCheckpoint() : [];
        Assert.Equal(shown, machine.Pixels);
        if (restore)
        {
            machine = Machine(0, 0x3ff);
            Assert.True(machine.TryRestoreCheckpoint(checkpoint, out string? error), error);
        }
        machine.Write(VideoControl, 0x42);
        machine.RunFrame();
        Assert.Equal(Split(0), Rows(machine));

        machine.RunFrame();
        Assert.Equal(Split(50), Rows(machine));
    }

    /// <summary>A hit is neither lost nor repeated by a checkpoint at any instruction around it, and the lines drawn so far stay.</summary>
    [Fact]
    public void ACheckpointAroundAHitRaisesItOnce()
    {
        Gpl162xx source = Machine(288, 68);
        long hit = Field + HitTime(288, 68);
        while (source.Cpu.PendingCycles < hit - 100)
        {
            source.StepInstruction();
        }
        while (source.Cpu.PendingCycles < hit + 200)
        {
            Gpl162xx restored = Machine(0, 0x3ff);
            Assert.True(restored.TryRestoreCheckpoint(source.CreateCheckpoint(), out string? error), error);
            restored.RunFrame();
            Assert.Equal(2, restored.Peek(Hits));
            Assert.Equal(Split(50), Rows(restored));
            source.StepInstruction();
        }
    }
}
