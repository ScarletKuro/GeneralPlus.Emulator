// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics.CodeAnalysis;
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Chips.Gpl951xx;
using GeneralPlus.Core.Peripherals.Sound;

static class RegressionTests
{
    private static int checks;
    private static void Expect([DoesNotReturnIf(false)] bool condition, string message)
    {
        checks++;
        if (!condition)
        {
            throw new Exception(message);
        }
    }

    private static (UnspCpu Cpu, ushort[] Memory) Program(params ushort[] code)
    {
        var memory = new ushort[0x400000];
        var cpu = new UnspCpu(new ArrayBus(memory), Gpl951xx.MemoryLayout);
        memory[0x8fff] = 0x8000;
        code.CopyTo(memory, 0x8000);
        cpu.Reset();
        return (cpu, memory);
    }

    public static void Run()
    {
        ushort[] memory;
        var (cpu, _) = Program(0x9309, 0xffff, 0x0241, 0x5e01, 0x9243, 0x9247);
        Expect(cpu.ProgramCounter == 0x8000, "Reset reads the internal vector.");
        Expect(cpu.Step() == 2 && cpu.State.Registers[1] == 65535, "Immediate load and cycle count.");
        Expect(cpu.Step() == 1 && cpu.State.Registers[1] == 0, "16-bit addition wraps.");
        Expect((cpu.State.Registers[6] & (UnspCpu.Carry | UnspCpu.Zero)) == (UnspCpu.Carry | UnspCpu.Zero), "Carry and zero flags.");
        Expect(cpu.Step() == 4 && cpu.ProgramCounter == 0x8005, "Taken relative branch cycles and word addressing.");
        cpu.Step();
        Expect(cpu.State.Registers[1] == 7, "Branch skips unwanted load.");
        cpu.SetProgramCounter(0x10000);
        cpu.DataSegment = 37;
        Expect(cpu.ProgramCounter == 0x10000 && cpu.DataSegment == 37, "Independent code/data segments.");
        cpu.SetProgramCounter(0x400000);
        Expect(cpu.ProgramCounter == 0, "22-bit code addressing wraps.");

        (cpu, memory) = Program(0xf040, 0x8100);
        memory[0x8100] = 0x9a90;
        cpu.State.Registers[0] = 0x200;
        Expect(cpu.Step() == 3 && cpu.ProgramCounter == 0x8100 && cpu.State.Registers[0] == 0x1fe, "Far call stack.");
        cpu.Step();
        Expect(cpu.ProgramCounter == 0x8002 && cpu.State.Registers[0] == 0x200, "Far return stack.");

        (cpu, _) = Program(0xff80, 0x8e20, 0xff80, 0x0e20);
        cpu.State.Registers[0] = 0x200;
        for (int i = 8; i < 16; i++)
        {
            cpu.State.Registers[i] = (uint)(0xa000 + i);
        }

        cpu.Step();
        Expect(cpu.State.Registers[0] == 0x1f8, "Extended push saves eight registers.");
        cpu.State.Registers[8..].Clear();
        cpu.Step();
        for (int i = 8; i < 16; i++)
        {
            Expect(cpu.State.Registers[i] == 0xa000 + i, "Extended pop restores register.");
        }

        ushort[] shifts = [0x9341, 0xc954, 0x9582, 0xc954, 0x9783, 0xc954, 0x9984];
        for (int boundary = 0; boundary < shifts.Length; boundary++)
        {
            (cpu, memory) = Program(shifts);
            cpu.State.Registers[0] = 0x200;
            cpu.State.Registers[1] = 0x8001;
            cpu.State.Registers[2] = 0x8002;
            cpu.State.Registers[3] = 0x8003;
            cpu.State.Registers[4] = 0;
            ushort[] handler = [0xdaa8, 0x9309, 0xffff, 0x9361, 0x90a8, 0x9a98];
            handler.CopyTo(memory, 0x8100);
            cpu.VectorBase = 0x100;
            memory[0x108] = 0x8100;
            cpu.State.EnableIrq = 1;
            for (int i = 0; i < shifts.Length; i++)
            {
                if (i == boundary)
                {
                    cpu.SetInterruptLine(UnspCpu.Irq0Line, true);
                }

                cpu.Step();
                if (i == boundary)
                {
                    cpu.SetInterruptLine(UnspCpu.Irq0Line, false);
                    for (int j = 0; j < 5; j++)
                    {
                        cpu.Step();
                    }
                }
            }
            Expect(cpu.State.Registers[1] == 2 && cpu.State.Registers[2] == 5 &&
                cpu.State.Registers[3] == 7 && cpu.State.Registers[4] == 1,
                $"Audio IRQ preserves the foreground multiword shift at boundary {boundary} (clock jump regression).");
        }

        (cpu, memory) = Program(0xf165);
        cpu.State.Registers[0] = 0x200;
        cpu.VectorBase = 0x100;
        memory[0x106] = 0x8100;
        memory[0x8100] = 0x9a98;
        cpu.State.EnableFiq = 1;
        cpu.State.Irq = 1;
        cpu.State.ShiftBuffer = 3;
        cpu.State.IrqShiftBuffer = 5;
        cpu.SetInterruptLine(UnspCpu.FiqLine, true);
        cpu.Step();
        cpu.Flags = (ushort)((cpu.Flags & ~0x780) | 0x380);
        Expect(cpu.State.FiqShiftBuffer == 7 && cpu.State.IrqShiftBuffer == 5 && cpu.State.ShiftBuffer == 3, "FIQ preemption isolates all three shift buffers.");
        cpu.SetInterruptLine(UnspCpu.FiqLine, false);
        cpu.Step();
        Expect(((cpu.Flags >> 7) & 15) == 5, "FIQ return restores the IRQ context.");
        cpu.State.Irq = 0;
        cpu.State.NestedInterrupts = 1;
        cpu.State.EnableIrq = 1;
        cpu.State.Priority = 8;
        memory[0x108] = 0x8100;
        cpu.SetInterruptLine(UnspCpu.Irq0Line, true);
        cpu.Step();
        cpu.State.ShiftBuffer = 9;
        cpu.SetInterruptLine(UnspCpu.Irq0Line, false);
        cpu.Step();
        Expect(cpu.State.ShiftBuffer == 3, "Nested IRQ restores SB through stacked FR.");

        (cpu, _) = Program(0xf162);
        try
        {
            cpu.Step();
            throw new Exception("Unsupported opcode was accepted.");
        }
        catch (NotSupportedException e)
        {
            Expect(e.Message.Contains("f162"), "Unsupported opcode reports the offending instruction.");
        }

        short[] samples = [1234, 0, 0, -2345, 30000, 10000, -30000, -10000, 1000, -1000, 17];
        AudioOutput.CenterMono(samples);
        Expect(samples.SequenceEqual(new short[] { 1234, 1234, -2345, -2345, 32767, 32767, -32768, -32768, 0, 0, 17 }), "Speaker mix preserves single DAC volume, saturates, and leaves incomplete pair untouched.");
        Console.WriteLine($"PASS: {checks} managed CPU/interrupt/audio regression checks.");
    }
}
