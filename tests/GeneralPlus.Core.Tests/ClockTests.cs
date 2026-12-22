// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class ClockTests
{
    [Theory]
    [InlineData(0, 8_000_000ul)]
    [InlineData(0x8008, 96_000_000ul)]
    [InlineData(0x8009, 48_000_000ul)]
    [InlineData(0x800f, 750_000ul)]
    [InlineData(0x4000, 32768ul)]
    [InlineData(0x4007, 256ul)]
    public void ClockControlSelectsSourceAndDivider(int control, ulong frequency)
    {
        var machine = new Gpl951xx();
        machine.Bus.Write(0x7807, (ushort)control);
        Assert.Equal(frequency, machine.CpuClockHz);
        Assert.Equal(frequency, machine.SystemClockHz);
    }

    [Theory]
    [InlineData(0x0018, 96_000_000ul)]
    [InlineData(0x0e18, 96_000_000ul)] // SPI flash clock bits do not affect the PLL.
    [InlineData(0x0010, 64_000_000ul)]
    [InlineData(0x000c, 48_000_000ul)]
    [InlineData(0x0002, 8_000_000ul)]
    [InlineData(0x0001, 8_000_000ul)] // Below the documented range.
    [InlineData(0x001f, 96_000_000ul)] // Above the documented range.
    public void PllSelectionSetsTheFastClockInFourMegahertzSteps(int selection, ulong frequency)
    {
        var machine = new Gpl951xx();
        machine.Bus.Write(0x7817, (ushort)selection);
        machine.Bus.Write(0x7807, 0x8008);

        Assert.Equal(frequency, machine.PllClockHz);
        Assert.Equal(frequency, machine.CpuClockHz);
        machine.Bus.Write(0x7807, 0x8009);
        Assert.Equal(frequency / 2, machine.CpuClockHz);
    }

    [Fact]
    public void PllSelectionResetsToTheNominalNinetySixMegahertz()
    {
        var machine = new Gpl951xx();

        Assert.Equal(0x0018, machine.Bus.Read(0x7817));
        Assert.Equal(96_000_000ul, machine.PllClockHz);
    }

    [Fact]
    public void PllSelectionChangeMovesTheCpuClockWhileThePllIsSelected()
    {
        var machine = new Gpl951xx();
        machine.Bus.Write(0x7807, 0x8008);
        machine.Bus.Write(0x7817, 0x000c);

        Assert.Equal(48_000_000ul, machine.CpuClockHz);
        machine.Bus.Write(0x0100, 0xee41); // jmp self: 4 cycles
        machine.Cpu.SetProgramCounter(0x0100);
        machine.StepInstruction();
        Assert.Equal(4ul, machine.Cycles); // 4 cycles at 48 MHz are 4 master ticks.
    }

    [Fact]
    public void FirmwareClockWriteTakesEffectAfterTheWritingInstruction()
    {
        ushort[] program = [0x9309, 0x8008, 0xd319, 0x7807, 0x9241, 0x9442];
        var boot = new byte[MemoryBus.BootRomSize];
        for (int index = 0; index < program.Length; index++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(index * 2), program[index]);
        }
        BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(8190), 0x8000);
        var machine = new Gpl951xx(boot);
        machine.StepInstruction();
        Assert.Equal(12ul, machine.Cycles);
        machine.StepInstruction();
        Assert.Equal(24ul, machine.Cycles);
        Assert.Equal(96_000_000ul, machine.CpuClockHz);
        machine.StepInstruction();
        Assert.Equal(24ul, machine.Cycles);
        machine.StepInstruction();
        Assert.Equal(25ul, machine.Cycles);
    }

    [Fact]
    public void ClockSourceChangeRetainsTheFractionalMasterTick()
    {
        var machine = new Gpl951xx();
        machine.Bus.Write(0x100, 0xf165);
        machine.Bus.Write(0x101, 0xf165);
        machine.Cpu.SetProgramCounter(0x100);
        machine.Bus.Write(0x7807, 0x8008);
        machine.StepInstruction();
        Assert.Equal(0ul, machine.Cycles);
        machine.Bus.Write(0x7807, 0x4000);
        machine.StepInstruction();
        Assert.Equal(1465ul, machine.Cycles);
    }

    [Fact]
    public void SystemTimerKeepsItsFractionalPhaseAcrossClockWrites()
    {
        var machine = SyntheticMachine.Create();
        machine.Bus.Write(0x7a24, 0xfffe);
        machine.Bus.Write(0x7a20, 0x2060);
        machine.Advance(1); // Half a timer tick at 48 MHz / 2.
        machine.Bus.Write(0x7807, 0x8008);
        machine.Advance(1); // Another full timer tick at 96 MHz / 2.
        Assert.Equal((ushort)0xffff, machine.Bus.Read(0x7a2a));
        Assert.Equal(0, machine.Bus.Read(0x7a20) & 0x8000);
        machine.Advance(1);
        Assert.NotEqual(0, machine.Bus.Read(0x7a20) & 0x8000);
    }

    // Crystal sources are one divided clock: timers counting 4096 Hz overflow
    // on its shared edges however far apart they were enabled.
    [Fact]
    public void TimersOnACrystalSourceOverflowOnTheSameEdges()
    {
        var machine = SyntheticMachine.Create();
        machine.Bus.Write(0x7a12, 0xffff);
        machine.Bus.Write(0x7a1a, 0xffff);
        machine.Advance(35000);
        machine.Bus.Write(0x7a10, 0x2064);
        machine.Advance(5000);
        machine.Bus.Write(0x7a18, 0x2064);
        // Clear Timer C's flag from the edge after it started.
        machine.Bus.Write(0x7a10, 0xa064);
        // Edges fall every 48 MHz / 4096 = 11718.75 master ticks from time zero;
        // 5000 ticks later both timers wait for the same one.
        ulong phase = machine.Cycles * 4096 % Gpl951xx.TimebaseHz;
        ulong next = (Gpl951xx.TimebaseHz - phase + 4095) / 4096;
        machine.Advance(next - 1);
        Assert.Equal(0, machine.Bus.Read(0x7a10) & 0x8000);
        Assert.Equal(0, machine.Bus.Read(0x7a18) & 0x8000);
        machine.Advance(1);
        Assert.NotEqual(0, machine.Bus.Read(0x7a10) & 0x8000);
        Assert.NotEqual(0, machine.Bus.Read(0x7a18) & 0x8000);
    }

    [Fact]
    public void SlowTimerClockDoesNotTruncateFractionalPeriods()
    {
        var machine = SyntheticMachine.Create();
        machine.Bus.Write(0x7807, 0x4000);
        machine.Bus.Write(0x7a24, 0xfffe);
        machine.Bus.Write(0x7a20, 0x2060);
        machine.Advance(5859);
        Assert.Equal(0, machine.Bus.Read(0x7a20) & 0x8000);
        machine.Advance(1);
        Assert.NotEqual(0, machine.Bus.Read(0x7a20) & 0x8000);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0x8008)]
    [InlineData(0x4007)]
    public void AudioAndRtcUseElapsedTimeRegardlessOfCpuFrequency(int control)
    {
        var machine = SyntheticMachine.Create();
        machine.Bus.Write(0x7807, (ushort)control);
        machine.Advance(Gpl951xx.TimebaseHz);
        Assert.Equal(32768ul, machine.Rtc.Ticks);
        Assert.Equal(PcmFormat.SampleRate * PcmFormat.Channels, machine.Audio.Count);
    }

    [Fact]
    public void VideoIrqAndSyncPinFollowTheSameEdgesDuringAdvance()
    {
        var machine = SyntheticMachine.Create();
        machine.ConfigureDisplaySync(0, 0);
        machine.Bus.Write(0x7062, 1);
        ulong blank = Gpl951xx.FrameCycles * 9 / 10;
        machine.Advance(blank - 1);
        Assert.Equal(0, machine.Bus.Read(0x7063) & 1);
        machine.Advance(1);
        Assert.Equal(1, machine.Bus.Read(0x7063) & 1);
        Assert.Equal(1, machine.Bus.Read(0x7860) & 1);
        Assert.NotEqual(0u, machine.Cpu.State.PendingInterrupts & (1 << 6));
        machine.Bus.Write(0x7063, 1);
        machine.Advance(1);
        Assert.Equal(0, machine.Bus.Read(0x7063) & 1);
        machine.Advance(Gpl951xx.FrameCycles - blank - 1);
        Assert.Equal(0, machine.Bus.Read(0x7860) & 1);
        machine.Advance(blank);
        Assert.Equal(1, machine.Bus.Read(0x7063) & 1);
    }

    [Fact]
    public void TimerInterruptIsAcceptedAtTheInstructionThatCrossesItsDeadline()
    {
        var machine = SyntheticMachine.Create();
        machine.Cpu.VectorBase = 0x100;
        machine.Bus.Write(0x10c, 0x200);
        machine.Cpu.State.EnableIrq = 1;
        machine.Cpu.State.Registers[0] = 0x1000;
        machine.Bus.Write(0x7a24, 0xfffe);
        machine.Bus.Write(0x7a20, 0x6060);
        machine.StepInstruction();
        Assert.Equal(0x200u, machine.Cpu.ProgramCounter);
        Assert.Equal(1u, machine.Cpu.State.Irq);
        Assert.Equal(8ul, machine.Cycles);
    }

    [Fact]
    public void ResumePreservesPipelineAndSubtickStateExactly()
    {
        var source = SyntheticMachine.Create();
        source.Bus.Write(0x7807, 0x8008);
        source.Cpu.State.Registers[7] = 0x100;
        source.Bus.Write(0x100, 0x9509);
        source.Bus.Write(0x101, 0x200);
        source.Bus.Write(0x102, 0x92c2);
        source.Bus.Write(0x103, 0x9241);
        source.StepInstruction();
        var restored = SyntheticMachine.Create();
        Assert.True(restored.TryRestoreCheckpoint(source.CreateCheckpoint(), out string? error), error);
        source.StepInstruction();
        restored.StepInstruction();
        source.StepInstruction();
        restored.StepInstruction();
        Assert.True(source.CreateCheckpoint().AsSpan().SequenceEqual(restored.CreateCheckpoint()));
        Assert.Equal(source.Audio, restored.Audio);
    }
}
