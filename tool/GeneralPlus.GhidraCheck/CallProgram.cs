// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using GeneralPlus.Diagnostics.Code;

namespace GeneralPlus.GhidraCheck;

/// <summary>
/// Runs a small program that replaces its functions between calls and exports it like the debugger
/// does, for CheckCalls.java to look for the right calls in Ghidra's C code.
/// </summary>
internal static class CallProgram
{
    private const int Start = 0x1800;
    private const int Main = 0x1000;
    private const int Ordinary = 0x0200;
    private const int Calculated = 0x0210;
    private const int FarReader = 0x0240;
    private const int Adder = 0x0260;
    private const int Replaced = 0x0400;
    private const int ReplacedCalculated = 0x0700;
    private const int AcrossPages = 0x0aff;
    private const int CallsEither = 0x0280;
    private const int Either = 0x0e00;
    private const int JumpsEarlier = 0x0290;
    private const int JumpsLater = 0x02a0;
    private const int Continued = 0x1200;
    // Its versions differ only at the end, many pages after the start.
    private const int Long = 0x2080;
    private const int LongLength = 0x590;

    private const ushort Return = 0x9a90;
    private const ushort PushR1 = 0xd288;
    private const int MaximumSteps = 10_000;

    private static readonly int[] ReplacedPlaces = [Replaced, ReplacedCalculated, AcrossPages, Either, Continued];

    /// <summary>Writes the export, and expected.txt: a function, then texts its C code has in this order.</summary>
    public static void Write(string folder)
    {
        var machine = new Gpl951xx(new byte[8192], new byte[0x100000]);
        Span<ushort> memory = machine.Bus.Memory;
        Put(memory, Ordinary, [0x9241, Return]); // r1 = 1
        Put(memory, Calculated, [0x9242, Return]); // r1 = 2
        // push bp; bp = sp + 1; r2 = [bp+4]; ds = r2; r1 = [bp+3]; r1 = ds:[r1]; pop bp; retf
        Put(memory, FarReader, [0xda88, 0x0b08, 0x0001, 0x9404, 0xf02a, 0x9203, 0x92e1, 0x9888, Return]);
        // push bp; bp = sp + 1; r1 = [bp+3]; r1 += [bp+4]; pop bp; retf
        Put(memory, Adder, [0xda88, 0x0b08, 0x0001, 0x9203, 0x0204, 0x9888, Return]);
        Put(memory, CallsEither, [.. Call(Either), Return]);
        Put(memory, JumpsEarlier, [0xfe80, Continued]);
        Put(memory, JumpsLater, [0xfe80, Continued]);
        Load(memory, 0x11);

        ushort[] first =
        [
            .. Call(Ordinary), .. CallCalculated(Calculated),
            .. Push(0x0012), .. Push(0x3456), .. Call(FarReader), 0x0042, // sp += 2
            .. Push(0x0777), .. Push(0x0666), .. Call(Adder), 0x0042,
            .. Call(Replaced), .. CallCalculated(ReplacedCalculated), .. Call(AcrossPages), .. Call(CallsEither), .. Call(JumpsEarlier),
            .. Call(Long)
        ];
        ushort[] second = [.. Call(Replaced), .. Call(ReplacedCalculated), .. Call(AcrossPages), .. Call(CallsEither), .. Call(JumpsLater),
            .. Call(Long), Return];
        Put(memory, Main, [.. first, .. second]);
        Put(memory, Start, [.. Call(Main), 0xee41]);
        machine.Cpu.State.Registers[0] = 0x6000;
        machine.Cpu.SetProgramCounter(Start);

        var recorder = new CodeRecorder();
        RunTo(machine, recorder, Main + (uint)first.Length);
        Load(memory, 0x22);
        RunTo(machine, recorder, Start + 2);

        CodeExport.Write(folder, recorder, machine, [], []);
        File.WriteAllLines(Path.Combine(folder, "expected.txt"),
        [
            Expect(Main, Current(Ordinary), Current(Calculated), Current(FarReader) + "((undefined2 *)0x123456)", Current(Adder) + "(0x666,0x777)",
                Earlier(Replaced), Earlier(ReplacedCalculated), Earlier(AcrossPages), Current(CallsEither), Current(JumpsEarlier), Earlier(Long),
                Current(Replaced), Current(ReplacedCalculated), Current(AcrossPages), Current(CallsEither), Current(JumpsLater), Current(Long)),
            Expect(CallsEither, "Went to", "::", Current(Either)),
            Expect(JumpsEarlier, Earlier(Continued)),
            Expect(JumpsLater, "0x22")
        ]);
    }

    /// <summary>Loads one version of the replaced functions; each returns the value.</summary>
    private static void Load(Span<ushort> memory, ushort value)
    {
        foreach (int place in ReplacedPlaces)
        {
            Put(memory, place, [0x9309, value, Return]);
        }
        Put(memory, Long, [.. Enumerable.Repeat((ushort)0x9241, LongLength), 0x9309, value, Return]);
    }

    private static void RunTo(IMachine machine, CodeRecorder recorder, uint address)
    {
        for (int steps = 0; machine.Cpu.ProgramCounter != address; steps++)
        {
            if (steps == MaximumSteps)
            {
                throw new InvalidOperationException($"The program does not reach {address:x6}; it is at {machine.Cpu.ProgramCounter:x6}.");
            }
            recorder.BeforeInstruction(machine, machine.Cpu.ProgramCounter);
            machine.StepInstruction();
        }
    }

    private static ushort[] Call(int address) => [0xf040, (ushort)address];

    /// <summary>r3 = address; r4 = 0; call mr.</summary>
    private static ushort[] CallCalculated(int address) => [0x970b, (ushort)address, 0x9840, 0xf161];

    private static ushort[] Push(ushort value) => [0x9309, value, PushR1];

    private static void Put(Span<ushort> memory, int address, ushort[] words) => words.CopyTo(memory[address..]);

    // CheckCalls.java gives the functions these names.
    private static string Current(int address) => $"current_{address:x6}";

    private static string Earlier(int address) => $"earlier_{address:x6}";

    private static string Expect(int function, params string[] texts) => string.Join('\t', [Current(function), .. texts]);
}
