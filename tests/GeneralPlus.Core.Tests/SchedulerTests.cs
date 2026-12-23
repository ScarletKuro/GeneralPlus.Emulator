// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class SchedulerTests
{
    [Fact]
    public void BatchedFramesMatchSingleInstructionSteppingWhilePollingTimers()
    {
        Gpl951xx batched = CreatePollingMachine();
        Gpl951xx stepped = CreatePollingMachine();

        for (int frame = 1; frame <= 3; frame++)
        {
            batched.RunFrame();
            while (stepped.Cycles < Gpl951xx.FrameCycles * (ulong)frame)
            {
                stepped.StepInstruction();
            }

            Assert.Equal(stepped.Cycles, batched.Cycles);
            Assert.Equal(stepped.Instructions, batched.Instructions);
            Assert.Equal(stepped.Bus.Memory, batched.Bus.Memory);
        }
        Assert.NotEqual(0, batched.Bus.Memory[0x0100]);
    }

    [Fact]
    public void BatchedFramesMatchSingleInstructionSteppingWithTimerInterrupts()
    {
        Gpl951xx batched = CreatePollingMachine(interrupts: true);
        Gpl951xx stepped = CreatePollingMachine(interrupts: true);

        for (int frame = 1; frame <= 3; frame++)
        {
            batched.RunFrame();
            while (stepped.Cycles < Gpl951xx.FrameCycles * (ulong)frame)
            {
                stepped.StepInstruction();
            }

            Assert.Equal(stepped.Cycles, batched.Cycles);
            Assert.Equal(stepped.Instructions, batched.Instructions);
            Assert.Equal(stepped.Bus.Memory, batched.Bus.Memory);
        }
        Assert.Equal(0xe060, batched.Bus.Memory[0x0101]);
        Assert.Equal(0x6060, batched.Bus.Memory[0x7a00] & 0x7fff);
    }

    [Fact]
    public void TimerShortenedBelowItsElapsedPhaseOverflowsAtTheNextInstruction()
    {
        // The program never reads the timer, so only the scheduled edge can
        // bring the overflow forward.
        Gpl951xx batched = CreatePollingMachine(interrupts: true, pollTimer: false);
        Gpl951xx stepped = CreatePollingMachine(interrupts: true, pollTimer: false);
        foreach (Gpl951xx machine in new[] { batched, stepped })
        {
            // Count slowly (SYSCLK/256) without interrupts for most of a
            // period, then switch to SYSCLK/2 so the elapsed phase already
            // exceeds the new period. Writing bit 15 clears the overflow flag
            // left by the slow phase, so only the new overflow can interrupt.
            machine.Bus.Write(0x7a00, 0x2061);
            machine.Advance(Gpl951xx.FrameCycles - 1000);
            machine.Bus.Write(0x7a00, 0xe060);
        }

        batched.RunFrame();
        while (stepped.Cycles < Gpl951xx.FrameCycles)
        {
            stepped.StepInstruction();
        }

        Assert.Equal(stepped.Cycles, batched.Cycles);
        Assert.Equal(stepped.Instructions, batched.Instructions);
        Assert.Equal(stepped.Bus.Memory, batched.Bus.Memory);
        Assert.Equal(0xe060, batched.Bus.Memory[0x0101]);
    }

    [Fact]
    public void FirmwareTimerWriteCompletesElapsedTimeUnderTheOldConfiguration()
    {
        // r1 = 0xe060; [0x7a00] = r1; jmp self. The write happens while CPU
        // time is still pending, so the elapsed interval must be integrated
        // with the old (slow) source before the new control value is stored.
        Gpl951xx batched = CreateTimerRewriteMachine();
        Gpl951xx stepped = CreateTimerRewriteMachine();

        batched.RunFrame();
        while (stepped.Cycles < Gpl951xx.FrameCycles)
        {
            stepped.StepInstruction();
        }

        Assert.Equal(stepped.Cycles, batched.Cycles);
        Assert.Equal(stepped.Instructions, batched.Instructions);
        Assert.Equal(stepped.Bus.Memory, batched.Bus.Memory);
        Assert.Equal(0xe060, batched.Bus.Memory[0x0101]);
    }

    [Fact]
    public void CheckpointWithAPendingTimerOverflowRestores()
    {
        Gpl951xx machine = CreatePollingMachine(interrupts: true, pollTimer: false);
        machine.Bus.Write(0x7a00, 0x2061);
        machine.Advance(40_000);
        // The elapsed phase now exceeds the shortened period.
        machine.Bus.Write(0x7a00, 0xe060);
        byte[] checkpoint = machine.CreateCheckpoint();
        Gpl951xx restored = CreatePollingMachine(interrupts: true, pollTimer: false);

        Assert.True(restored.TryRestoreCheckpoint(checkpoint, out string? error), error);
        machine.RunFrame();
        restored.RunFrame();
        Assert.Equal(machine.Cycles, restored.Cycles);
        Assert.Equal(machine.Instructions, restored.Instructions);
        Assert.Equal(machine.Bus.Memory, restored.Bus.Memory);
    }

    [Fact]
    public void IdleEdgeSourcesDoNotShortenTheSchedulingHorizon()
    {
        // No timers or timebases are enabled; the audio sample clock is the
        // nearest edge.
        var machine = SyntheticMachine.Create();
        machine.Advance(10);

        Assert.Equal(990ul, Math.Min(machine.TicksUntilNextVisibleEvent(), machine.TicksUntilNextSample()));
    }

    [Fact]
    public void HostClockWriteAppliesBeforeTheNextInstruction()
    {
        var machine = SyntheticMachine.Create();

        machine.StepInstruction();

        // SyntheticMachine selects 48 MHz from the host; one jump costs four
        // cycles, which is exactly four 48 MHz master ticks.
        Assert.Equal(4ul, machine.Cycles);
    }

    private static Gpl951xx CreateTimerRewriteMachine()
    {
        Gpl951xx machine = CreateMachine([0x9309, 0xe060, 0xd311, 0x7a00, 0xee41]);
        InstallAcknowledgingHandler(machine);
        // Timer A counts SYSCLK/256 for most of a period before firmware
        // switches it to SYSCLK/2, whose period the elapsed phase exceeds.
        machine.Bus.Write(0x7a02, 0xff00);
        machine.Bus.Write(0x7a00, 0x2061);
        machine.Advance(40_000);
        return machine;
    }

    private static void InstallAcknowledgingHandler(Gpl951xx machine)
    {
        // handler: r1 = 0xe060; [0x7a00] = r1 (acknowledge); [0x0101] = r1; reti
        ushort[] handler = [0x9309, 0xe060, 0xd311, 0x7a00, 0xd311, 0x0101, 0x9a98];
        for (int index = 0; index < handler.Length; index++)
        {
            machine.Bus.Write((uint)(0x200 + index), handler[index]);
        }
        machine.Cpu.VectorBase = 0x100;
        machine.Bus.Write(0x10c, 0x200);
        machine.Cpu.State.EnableIrq = 1;
        machine.Cpu.State.Registers[0] = 0x1000;
    }

    private static Gpl951xx CreatePollingMachine(bool interrupts = false, bool pollTimer = true)
    {
        // loop: r1 = [0x7a04]; [0x0100] = r1; jmp loop  (or: jmp self)
        ushort[] program = pollTimer ? [0x9311, 0x7a04, 0xd311, 0x0100, 0xee45] : [0xee41];
        Gpl951xx machine = CreateMachine(program);
        // Timer A counts SYSCLK/2 with a short period, so its counter changes
        // between polls and its overflows are frequent scheduler events.
        machine.Bus.Write(0x7a02, 0xff00);
        if (interrupts)
        {
            InstallAcknowledgingHandler(machine);
        }
        machine.Bus.Write(0x7a00, interrupts ? (ushort)0x6060 : (ushort)0x2060);
        return machine;
    }

    private static Gpl951xx CreateMachine(ushort[] program)
    {
        var boot = new byte[MemoryBus.BootRomSize];
        for (int index = 0; index < program.Length; index++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(index * 2), program[index]);
        }
        BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(boot.Length - 2), 0x8000);
        var machine = new Gpl951xx(boot);
        machine.Bus.Write(0x7807, 0x8009); // 96 MHz PLL / 2 = 48 MHz.
        return machine;
    }
}
