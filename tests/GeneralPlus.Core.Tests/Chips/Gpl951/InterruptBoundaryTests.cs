// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl951;

/// <summary>
/// Runs short guest programs with a timer interrupt arriving at every cycle before, during
/// and after them. Single steps and whole frames must agree, and no interrupt may be lost
/// or leave the CPU stopped.
/// </summary>
public sealed class InterruptBoundaryTests
{
    private const uint Program = 0x300;
    private const uint Interrupts = 0x101;
    private const uint Passes = 0x102;
    private const uint TimerPeriod = 2 * 0x4000;
    private const uint LongestProgram = 100;

    // idle: r1 = 0x5005; [0x780c] = r1 (WAIT); jmp idle
    private static readonly ushort[] Idle = [0x9309, 0x5005, 0xd311, 0x780c, 0xee45];

    private static Gpl951xx Machine(uint cyclesToInterrupt, ushort[] program)
    {
        Gpl951xx machine = SyntheticMachine.Create();
        Load(machine, Program, program);
        // r3 = [Interrupts]; r3 += 1; [Interrupts] = r3; r3 = 0xe060; [0x7a00] = r3 (acknowledge); reti
        Load(machine, 0x200,
            [0x9711, (ushort)Interrupts, 0x0641, 0xd713, (ushort)Interrupts, 0x970b, 0xe060, 0xd713, 0x7a00, 0x9a98]);
        machine.Cpu.VectorBase = 0x110;
        machine.Bus.Write(0x11c, 0x200);
        // Timer A counts half the system clock.
        machine.Bus.Write(0x7a02, 0xc000);
        machine.Bus.Write(0x7a00, 0x6060);
        machine.Advance(TimerPeriod - cyclesToInterrupt);
        machine.Cpu.State.Registers[0] = 0x1000;
        machine.Cpu.State.EnableIrq = 1;
        machine.Cpu.SetProgramCounter(Program);
        return machine;
    }

    private static void Load(Gpl951xx machine, uint address, ushort[] words)
    {
        foreach (ushort word in words)
        {
            machine.Bus.Write(address++, word);
        }
    }

    private static void Sweep(ushort[] program, Action<Gpl951xx, int> check)
    {
        for (uint cycles = 1; cycles <= LongestProgram; cycles++)
        {
            Gpl951xx running = Machine(cycles, program);
            Gpl951xx stepped = Machine(cycles, program);
            running.RunFrame();
            while (stepped.Frames == 0)
            {
                stepped.StepInstruction();
            }
            Assert.Equal(stepped.CreateDiagnosticState(), running.CreateDiagnosticState());

            for (int step = 0; step < 100 && !(running.Waiting && running.Cpu.State.PendingInterrupts == 0); step++)
            {
                running.StepInstruction();
            }
            Assert.True(running.Waiting, $"The program idles, with the interrupt {cycles} cycles after its start.");
            Assert.Equal(0u, running.Cpu.State.Irq);
            check(running, (int)(running.Cycles / TimerPeriod));
        }
    }

    [Fact]
    public void EveryInterruptEndsOneWait()
    {
        // loop: WAIT; r2 = [Passes]; r2 += 1; [Passes] = r2; jmp loop
        ushort[] program =
            [0x9309, 0x5005, 0xd311, 0x780c, 0x9511, (ushort)Passes, 0x0441, 0xd512, (ushort)Passes, 0xee4a];

        Sweep(program, (machine, overflows) =>
        {
            Assert.True(overflows > 10);
            Assert.Equal(overflows, machine.Bus.Read(Interrupts));
            // The first interrupt may come before or during the WAIT instead of ending it.
            Assert.InRange(machine.Bus.Read(Passes), overflows - 1, overflows);
        });
    }

    [Fact]
    public void InterruptsStayOutOfACriticalSectionAndAreNotLost()
    {
        // int off; r2 = [Interrupts]; r2 += 1; [Interrupts] = r2; int irq
        ushort[] program = [0xf140, 0x9511, (ushort)Interrupts, 0x0441, 0xd512, (ushort)Interrupts, 0xf141, .. Idle];

        Sweep(program, (machine, overflows) => Assert.Equal(overflows + 1, machine.Bus.Read(Interrupts)));
    }
}
