// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Core.Chips.Gpl951xx;

namespace GeneralPlus.CompilationCheck;

/// <summary>
/// Random boot-ROM programs from hostile states, run compiled and
/// interpreted: the registers as stored are compared at every marker write,
/// where a width or SR difference becomes visible, and the machines after
/// every frame (machine time, audio, checkpoint).
/// </summary>
/// <remarks>
/// A program sets registers to values such as 0xffff, then loops over random
/// fragments of forms blocks hold: ALU operations with immediates, the three
/// multiplies, MULS with a pointer at 0xffff (which wraps),
/// the extended register, immediate16 and stack forms, a DS wrap, shifts and
/// rotates; reads of stable registers (port C, LCD status) around writes
/// changing them, and LCD strobes queued with their captured latch, on a
/// machine with an external LCD. Other data accesses stay in RAM.
/// </remarks>
internal static class RandomizedPrograms
{
    private const int Programs = 40;
    private const int Frames = 6;
    private const ushort Marker = 0x780b;
    // ALU operations with a defined immediate form: add, adc, sub, sbc, cmp, neg, xor, load, or, and, test.
    private static readonly int[] Operations = [0x0, 0x1, 0x2, 0x3, 0x4, 0x6, 0x8, 0x9, 0xa, 0xb, 0xc];
    private static readonly int[] GeneralRegisters = [1, 2, 3, 4];
    private static readonly int[] OperandRegisters = [1, 2, 3, 4, 8, 9, 10, 11, 12, 13, 14, 15];

    /// <summary>Runs every program; returns 0 when all match, 2 at the first difference.</summary>
    /// <remarks>
    /// Odd seeds observe marker writes; even seeds run unobserved, so compiled
    /// code keeps its register fast paths (cached reads, direct stores, queued
    /// writes). The first frame of each also runs single-stepped.
    /// </remarks>
    public static int Run(BlockCompiler compiler)
    {
        int compiledBlocks = 0;
        long observations = 0;
        for (int seed = 1; seed <= Programs; seed++)
        {
            ushort[] program = Generate(new Random(seed));
            bool observed = seed % 2 == 1;
            Gpl951xx compiled = CreateMachine(program);
            Gpl951xx interpreted = CreateMachine(program);
            Gpl951xx stepped = CreateMachine(program);
            compiled.Cpu.BlockCompiler = compiler;
            List<string> compiledLog = observed ? Observe(compiled) : [];
            List<string> interpretedLog = observed ? Observe(interpreted) : [];
            List<string> steppedLog = observed ? Observe(stepped) : [];
            int programObservations = 0;
            for (int frame = 1; frame <= Frames; frame++)
            {
                compiled.RunFrame();
                interpreted.RunFrame();
                string? difference = Compare(compiled, compiledLog, interpreted, interpretedLog);
                if (difference is null && frame == 1)
                {
                    while (stepped.Cycles < Gpl951xx.FrameCycles)
                    {
                        stepped.StepInstruction();
                    }
                    string? steppingDifference = Compare(stepped, steppedLog, interpreted, interpretedLog);
                    difference = steppingDifference is null ? null : $"single stepping: {steppingDifference}";
                }
                if (difference is not null)
                {
                    Console.WriteLine($"random program {seed}: compiled execution differs in {difference} at frame {frame}");
                    compiled.Cpu.BlockCompiler = null;
                    return 2;
                }
                // Equal so far: a frame can hold hundreds of thousands of marker writes.
                programObservations += compiledLog.Count;
                compiledLog.Clear();
                interpretedLog.Clear();
            }
            if (compiled.Cpu.CompiledBlocks == 0 || (observed && programObservations == 0))
            {
                Console.WriteLine($"random program {seed}: did not exercise compiled code{(observed ? " or its observation point" : "")} (instructions={compiled.Instructions} skipped={compiled.SkippedLoopInstructions} uncompilable={compiled.Cpu.UncompilableBlocks} observations={programObservations})");
                compiled.Cpu.BlockCompiler = null;
                return 2;
            }
            compiledBlocks += compiled.Cpu.CompiledBlocks;
            observations += programObservations;
            compiled.Cpu.BlockCompiler = null;
            // Three machines per program: under WebAssembly the collector does
            // not keep up with their buffers on its own.
            GC.Collect();
        }
        Console.WriteLine($"random programs: {Programs} programs match for {Frames} frames and single-stepped for one ({compiledBlocks} blocks compiled, {observations} marker observations)");
        return 0;
    }

    /// <summary>
    /// A boot-ROM machine with an external LCD, whose controller state (in the
    /// checkpoint) records the order and captured latches of queued strobes.
    /// </summary>
    private static Gpl951xx CreateMachine(ushort[] program)
    {
        Gpl951xx machine = RegressionPrograms.CreateMachine(program);
        machine.ConfigureDisplay(320, 240, externalLcd: true);
        return machine;
    }

    /// <summary>The first difference between two machines after the same frames, or null.</summary>
    private static string? Compare(Gpl951xx machine, List<string> log, Gpl951xx reference, List<string> referenceLog)
    {
        return FirstDifference(log, referenceLog)
            ?? (machine.Cycles != reference.Cycles ? "machine time"
            : !machine.Audio.SequenceEqual(reference.Audio) ? "audio output"
            : !machine.CreateCheckpoint().AsSpan().SequenceEqual(reference.CreateCheckpoint()) ? "machine state"
            : null);
    }

    /// <summary>The registers as stored, PC aside, at every marker write.</summary>
    private static List<string> Observe(Gpl951xx machine)
    {
        var log = new List<string>();
        machine.Bus.RegisterAccessed += (address, _, write) =>
        {
            if (write && address == Marker)
            {
                log.Add(string.Join(",", Enumerable.Range(0, 16).Where(register => register != 7)
                    .Select(register => machine.Cpu.State.Registers[register].ToString("x", CultureInfo.InvariantCulture))));
            }
        };
        return log;
    }

    private static string? FirstDifference(List<string> compiled, List<string> interpreted)
    {
        for (int index = 0; index < Math.Max(compiled.Count, interpreted.Count); index++)
        {
            string? left = index < compiled.Count ? compiled[index] : null;
            string? right = index < interpreted.Count ? interpreted[index] : null;
            if (left != right)
            {
                return $"registers at marker write {index} (compiled {left ?? "none"}, interpreted {right ?? "none"})";
            }
        }
        return null;
    }

    private static ushort[] Generate(Random random)
    {
        var words = new List<ushort>
        {
            0x9109, 0x2000, // sp = 0x2000
            0x9b09, 0x0300, // bp = 0x300
        };
        foreach (int register in GeneralRegisters)
        {
            words.AddRange([ImmediateOperation(0x9, register), Hostile(random)]);
        }
        for (int register = 8; register < 16; register++)
        {
            words.AddRange([0xff80, Extended(0x9, register, 0x40, 0), Hostile(random)]);
        }
        int loop = words.Count;
        // r1 ^= [random generator]: no iteration repeats the last, so the loop
        // fast-forward cannot skip the program instead of running it.
        words.AddRange([0x8311, 0x70e0]);
        int fragments = random.Next(10, 19);
        for (int fragment = 0; fragment < fragments; fragment++)
        {
            AddFragment(words, random);
            if (random.Next(3) == 0)
            {
                words.AddRange([0xd311, Marker]); // [marker] = r1
            }
        }
        words.AddRange([0xd311, Marker]);
        words.AddRange([0xbb0d, 0x0fff]); // bp &= 0x0fff: stores stay in RAM
        words.AddRange([0xfe80, (ushort)(0x8000 + loop)]); // goto loop
        return [.. words];
    }

    private static void AddFragment(List<ushort> words, Random random)
    {
        int rd = Pick(random, GeneralRegisters);
        int rs = Pick(random, GeneralRegisters);
        switch (random.Next(13))
        {
            case 0:
                // rd op= imm16
                words.AddRange([ImmediateOperation(Pick(random, Operations), rd), Hostile(random)]);
                break;
            case 1:
                words.Add((ushort)(0xf108 | (rd << 9) | rs)); // R4:R3 = rd * rs, signed
                break;
            case 2:
                words.Add((ushort)(0xf008 | (rd << 9) | rs)); // R4:R3 = rd * rs, unsigned by signed
                break;
            case 3:
                words.Add((ushort)(0xe008 | (rd << 9) | rs)); // R4:R3 = rd * rs, unsigned
                break;
            case 4:
                // MULS from 0xffff: the pointer wraps to 0; or MULS [r1], [r1], which advances r1 twice
                words.AddRange(random.Next(2) == 0
                    ? [0x9309, 0xffff, 0x9509, (ushort)random.Next(0x0400, 0x0f00), 0xf38a]
                    : [0x9309, (ushort)random.Next(0x0400, 0x0f00), 0xf389]);
                break;
            case 5:
                // Ra = Rb op imm16
                words.AddRange([0xff80, Extended(Pick(random, Operations), Pick(random, OperandRegisters), 0x40, Pick(random, OperandRegisters)), Hostile(random)]);
                break;
            case 6:
                // Ra op= Rb
                words.AddRange([0xff80, Extended(Pick(random, Operations), Pick(random, OperandRegisters), 0x00, Pick(random, OperandRegisters))]);
                break;
            case 7:
                // Extended push and pop: four registers moved to four others, or all eight back
                words.AddRange(random.Next(2) == 0 ? [0xff80, 0xc620, 0xff80, 0x4620] : [0xff80, 0x8e20, 0xff80, 0x0e20]);
                break;
            case 8:
                // DS wraps: ds = 63, r2 = 0xffff, r1 = ds:[++r2]
                words.AddRange([0xfe3f, 0x9509, 0xffff, 0x92fa]);
                break;
            case 10:
                // Stable register reads, which compiled code caches at entry, around
                // writes that change them: port C direction and latch, then its data
                // (pins in inputs, latch in outputs) and the LCD status.
                words.AddRange([0xd71b, 0x7872, 0x9311, 0x7872, 0xd91c, 0x7871, 0x9512, 0x7870, 0x8302, 0x9914, 0x705a]);
                break;
            case 11:
                // Queued LCD strobes, each capturing the data latch written before it:
                // [0x705b] = r1; r2 = data or command strobe; [0x7050] = r2; [0x705b] = r3; [0x7050] = r2
                words.AddRange([0xd319, 0x705b, 0x9509, random.Next(2) == 0 ? (ushort)0x00a1 : (ushort)0x0081, 0xd51a, 0x7050,
                    0xd71b, 0x705b, 0xd51a, 0x7050]);
                break;
            case 9:
                // r3 = r3 lsl 4 or r3 = r4 rol 2
                words.Add(random.Next(2) == 0 ? (ushort)0x975b : (ushort)0x978c);
                break;
            default:
                // r3 = 0, r3 += 0 + carry, [bp++] = r3
                words.AddRange([0x9640, 0x1640, 0xd6d5]);
                break;
        }
    }

    // rd op= imm16 (rd = rd op imm16; load ignores rd), the immediate in the next word.
    private static ushort ImmediateOperation(int operation, int rd)
    {
        return (ushort)((operation << 12) | (rd << 9) | 0x108 | rd);
    }

    // The extension word of Ra = Rb op ..., group 0x00 (register) or 0x40 (imm16), Ra and Rb in R0-R15.
    private static ushort Extended(int operation, int ra, int group, int rb)
    {
        return (ushort)((operation << 12) | ((ra & 7) << 9) | ((ra >> 3) << 8) | group | rb);
    }

    private static ushort Hostile(Random random)
    {
        return random.Next(5) switch
        {
            0 => 0xffff,
            1 => 0x8000,
            2 => 0x7fff,
            3 => 0x0000,
            _ => (ushort)random.Next(0x10000)
        };
    }

    private static int Pick(Random random, int[] values)
    {
        return values[random.Next(values.Length)];
    }
}
