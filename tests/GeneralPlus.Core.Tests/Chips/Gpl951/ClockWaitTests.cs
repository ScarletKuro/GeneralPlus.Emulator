// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl951;

/// <summary>
/// Loops that wait until the RTC's counter reaches a value. RunFrame may skip
/// their passes by computing what the count changes; StepInstruction executes
/// each, so both must leave the same machine.
/// </summary>
public sealed class ClockWaitTests
{
    private const uint Program = 0x300;
    private const uint Subroutine = 0x280;
    private const ushort Waits = 0x102;
    private const ushort Target = 0x103;
    private const ushort Scratch = 0x105;

    // r1 = 0x31; [0x79f1] = r1; r1 = 2; [0x79f3] = r1; r2 = [0x79f5]; r2 = r2 lsl 4 (twice);
    // the same for 0x30 into r3; r2 |= r3
    private static readonly ushort[] ReadClock =
    [
        0x9271, 0xd311, 0x79f1, 0x9242, 0xd311, 0x79f3, 0x9511, 0x79f5, 0x955a, 0x955a,
        0x9270, 0xd311, 0x79f1, 0x9242, 0xd311, 0x79f3, 0x9711, 0x79f5, 0xa503
    ];

    /// <summary>Waits for the target, counts the wait and sets the target 200 ticks (6 ms) later, for ever.</summary>
    /// <param name="extra">Instructions of each pass after reading the clock into r2.</param>
    private static ushort[] WaitProgram(params ushort[] extra)
    {
        // wait: ReadClock; extra; cmp r2, [Target]; jb wait
        var program = new List<ushort>([.. ReadClock, .. extra, 0x4512, Target]);
        program.Add((ushort)(0x0e40 + program.Count + 1));
        // r4 = [Waits]; r4 += 1; [Waits] = r4; r2 += 200; [Target] = r2; jmp wait
        program.AddRange([0x9911, Waits, 0x0841, 0xd914, Waits, 0x050a, 200, 0xd512, Target]);
        program.Add((ushort)(0xee40 + program.Count + 1));
        return program.ToArray();
    }

    private static Gpl951xx Machine(ushort[] program, bool interrupts = false, uint delay = 0)
    {
        Gpl951xx machine = SyntheticMachine.Create();
        Load(machine, Program, program);
        // retf
        Load(machine, Subroutine, [0x9a90]);
        machine.Cpu.State.Registers[0] = 0x1000;
        if (interrupts)
        {
            // push r3; r3 = [0x101]; r3 += 1; [0x101] = r3; r3 = 0xe060; [0x7a00] = r3; pop r3; reti
            Load(machine, 0x200,
                [0xd688, 0x9711, 0x0101, 0x0641, 0xd713, 0x0101, 0x970b, 0xe060, 0xd713, 0x7a00, 0x9488, 0x9a98]);
            machine.Cpu.VectorBase = 0x110;
            machine.Bus.Write(0x11c, 0x200);
            machine.Bus.Write(0x7a02, 0xc000);
            machine.Bus.Write(0x7a00, 0x6060);
            machine.Cpu.State.EnableIrq = 1;
        }
        machine.Advance(delay);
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

    private static Gpl951xx RunBoth(Func<Gpl951xx> create, int frames)
    {
        Gpl951xx running = create();
        Gpl951xx stepped = create();
        for (int frame = 0; frame < frames; frame++)
        {
            running.RunFrame();
            ulong end = stepped.Frames + 1;
            while (stepped.Frames < end)
            {
                stepped.StepInstruction();
            }
            Assert.Equal(stepped.Cycles, running.Cycles);
            Assert.Equal(stepped.Instructions, running.Instructions);
            Assert.Equal(stepped.CreateDiagnosticState(), running.CreateDiagnosticState());
            Assert.Equal(stepped.Audio, running.Audio);
            Assert.Equal(stepped.CreateCheckpoint(), running.CreateCheckpoint());
        }
        Assert.Equal(0ul, stepped.SkippedLoopInstructions);
        return running;
    }

    public static TheoryData<string, ushort[]> UnderstoodPasses => new()
    {
        { "nothing else", [] },
        { "[Scratch] = r2", [0xd512, Scratch] },
        { "r4 += r2, summing the count over all passes", [0x0902] },
        { "r4 = r2 ror 2; r4 ^= r2", [0x9972, 0x8902] },
        { "call: the count's flags are pushed and popped", [0xf040, (ushort)Subroutine] },
        { "push r2-r3; pop r2-r3", [0xd690, 0x9290] },
        { "r3 = r2 & 1; jne +1; r4 += 1: the path depends on the count", [0xb70a, 0x0001, 0x4e01, 0x0841] }
    };

    [Theory]
    [MemberData(nameof(UnderstoodPasses))]
    public void WaitIsSkippedExactly(string pass, ushort[] extra)
    {
        Gpl951xx machine = RunBoth(() => Machine(WaitProgram(extra)), frames: 4);

        Assert.True(machine.Bus.Memory[Waits] > 10, $"The waits end ({pass}).");
        Assert.True(machine.SkippedLoopInstructions > machine.Instructions / 4, $"The passes are skipped ({pass}).");
    }

    public static TheoryData<string, ushort[]> RefusedPasses => new()
    {
        { "r4 = [r2]", [0x98c2] },
        { "[watchdog] = r2", [0xd512, 0x780b] },
        { "[RTC write data] = r2", [0xd512, 0x79f2] }
    };

    [Theory]
    [MemberData(nameof(RefusedPasses))]
    public void CountUsedAsAnAddressOrWrittenToHardwareIsNotSkipped(string pass, ushort[] extra)
    {
        Gpl951xx machine = RunBoth(() => Machine(WaitProgram(extra)), frames: 2);

        Assert.True(machine.SkippedLoopInstructions == 0, $"The pass is executed ({pass}).");
    }

    /// <summary>
    /// An input that changes only now and then, reported or not, reaches a wait that
    /// polls its pin on the same pass; reported, it leaves the time between to be skipped.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnInputChangingDuringAWaitArrivesOnTime(bool reported)
    {
        const ulong period = 700_000;
        // Each pass adds the port's level, so one pass that sees it late shows: r1 = [IOE data]; r4 += r1.
        Gpl951xx machine = RunBoth(
            () =>
            {
                Gpl951xx created = Machine(WaitProgram(0x9311, 0x7880, 0x0901));
                ulong next = period;
                created.SampleInputs = time =>
                {
                    if (time >= next)
                    {
                        created.Buttons[4] ^= 1;
                        next = time + period;
                        if (reported)
                        {
                            created.InputsRestUntil = next;
                        }
                    }
                };
                created.InputsRestUntil = reported ? next : 0;
                return created;
            },
            frames: 4);

        Assert.True(machine.Bus.Memory[Waits] > 10);
        Assert.True(machine.SkippedLoopInstructions > machine.Instructions / 4);
    }

    /// <summary>Working out skips of a few passes costs more than executing them.</summary>
    [Fact]
    public void AWaitCutShortOnEveryTickIsSoonLeftAlone()
    {
        // Long passes, r4 += r2 again and again, so that only a few fit between two ticks.
        Gpl951xx machine = Machine(WaitProgram(Enumerable.Repeat((ushort)0x0902, 30).ToArray()));
        machine.SampleInputs = _ => { };

        for (int frame = 0; frame < 4; frame++)
        {
            machine.RunFrame();
        }

        Assert.InRange(machine.LoopRecordings.Recordings, 1ul, 1000ul);
    }

    [Fact]
    public void InterruptsDuringAWaitArriveOnTime()
    {
        // Each frame takes about 50 interrupts, each at another point of a pass.
        for (uint delay = 0; delay < 40; delay++)
        {
            Gpl951xx machine = RunBoth(() => Machine(WaitProgram(0xd512, Scratch), interrupts: true, delay), frames: 1);

            Assert.True(machine.Bus.Memory[0x101] > 10, "Interrupts arrive.");
            Assert.True(machine.SkippedLoopInstructions > 0, "The passes between them are skipped.");
        }
    }

    /// <summary>The voice must hear each value the passes store, also after a recorded pass that stored the same one.</summary>
    [Fact]
    public void VoicePlayingRamAWaitStoresTheCountInIsExact()
    {
        Gpl951xx machine = RunBoth(() =>
        {
            // r3 = r2 lsl 4; [Scratch] = r3
            Gpl951xx machine = Machine(WaitProgram(0x975a, 0xd713, Scratch));
            machine.Bus.Memory[Scratch + 1] = 0xffff; // end marker: loop back to the word
            machine.Bus.Write(0x7c00, Scratch);
            machine.Bus.Write(0x7c01, 0x6000); // 16-bit, looping
            machine.Bus.Write(0x7c02, Scratch - 1); // the word after it is played next
            machine.Bus.Write(0x7c03, 0x407f);
            machine.Bus.Write(0x7c05, 0x007f);
            machine.Bus.Write(0x7e00, 2);
            machine.Bus.Write(0x7b81, 0x7f);
            machine.Bus.Write(0x7b95, 0xffff); // manual envelopes
            machine.Bus.Write(0x7b80, 1);
            return machine;
        }, frames: 2);

        int values = machine.Audio.Distinct().Count();
        Assert.True(values > 2, $"The voice plays the changing word ({values} values).");
    }

    /// <summary>Whatever a pass does with the count, skipping must be exact or refused.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void RandomPassesMatchStepping(int seed)
    {
        var random = new Random(seed);
        int skipped = 0;
        for (int program = 0; program < 40; program++)
        {
            var extra = new List<ushort>();
            for (int count = random.Next(1, 9); count > 0; count--)
            {
                extra.AddRange(RandomInstruction(random));
            }
            ushort[] words = WaitProgram(extra.ToArray());

            Gpl951xx machine = RunBoth(() => Machine(words), frames: 1);

            skipped += machine.SkippedLoopInstructions > 0 ? 1 : 0;
        }
        Assert.InRange(skipped, 10, 40);
    }

    private static ushort[] RandomInstruction(Random random)
    {
        int left = random.Next(2, 5) << 9;
        int right = random.Next(2, 5);
        int[] operations = [0, 1, 2, 3, 4, 6, 8, 9, 10, 11, 12];
        int operation = operations[random.Next(operations.Length)] << 12;
        var word = (ushort)(Scratch + random.Next(4));
        return random.Next(9) switch
        {
            0 or 1 => [(ushort)(operation | left | 0x100 | right)],
            // Every shifted operand: ASR, LSL, LSR, ROL and ROR by 1 to 4.
            2 => [(ushort)(operation | left | 0x120 | (random.Next(4) << 3) | right)],
            3 => [(ushort)(operation | left | (random.Next(5, 7) << 6) | (random.Next(8) << 3) | right)],
            4 => [(ushort)(operation | left | 0x40 | random.Next(64))],
            5 => [(ushort)(operation | left | 0x108 | right), (ushort)random.Next(0x10000)],
            6 => [(ushort)(operation | left | 0x110 | right), word],
            7 => [(ushort)(0xd000 | left | 0x110 | right), word],
            // A branch on any condition over an increment.
            _ => [(ushort)((random.Next(14) << 12) | 0x0e01), (ushort)(left | 0x41)]
        };
    }
}
