// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951xx;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Storage;

internal static partial class IndependentBootRomTests
{
    private static PersistentSession Activity(PersistentSession session, string game, string save, string script)
    {
        var events = new Queue<(int Frame, int Button, bool Down)>(File.ReadLines(script)
            .Select(line => line.Split('#')[0].Trim())
            .Where(line => line.Length != 0)
            .Select(line =>
            {
                int[] parts = line.Split(',').Select(int.Parse).ToArray();
                if (parts.Length != 3 || parts[0] < 0 || parts[1] is < 0 or > 3 || parts[2] is < 0 or > 1)
                {
                    throw new InvalidDataException("Invalid independent activity input.");
                }
                return (Frame: parts[0], Button: parts[1], Down: parts[2] != 0);
            }).OrderBy(input => input.Frame));
        ulong initialTicks = session.Machine.Rtc.Ticks;
        ulong initialCycles = session.Machine.Cycles;
        uint reloads = 0;
        bool grass = false;
        long audible = 0;
        Gpl951xx? mirror = null;
        void Observe(Gpl951xx machine)
        {
            RegisterWriter write = machine.Bus.Registers.WriterOf(0x79f3)!;
            machine.Bus.Registers.MapWrite(0x79f3, (address, oldValue, value) =>
            {
                if (address == 0x79f3 && (value & 1) != 0 && machine.Bus.Memory[0x79f1] == 0x15)
                {
                    reloads++;
                }
                write(address, oldValue, value);
            });
        }
        Observe(session.Machine);
        for (int frame = 0; frame < 2100; frame++)
        {
            while (events.TryPeek(out var input) && input.Frame == frame)
            {
                events.Dequeue();
                session.Machine.SetButton(input.Button, input.Down);
                mirror?.SetButton(input.Button, input.Down);
            }
            session.Machine.RunFrame();
            if (mirror is not null)
            {
                mirror.RunFrame();
                if (!mirror.CreateCheckpoint().AsSpan().SequenceEqual(session.Machine.CreateCheckpoint())
                    || !mirror.Audio.SequenceEqual(session.Machine.Audio))
                {
                    throw new Exception("Independent running restore diverged during game continuation.");
                }
                if (frame == 959)
                {
                    mirror = null;
                }
            }
            grass |= session.Machine.Bus.Memory[0x1ed6] == 15 && session.Machine.Bus.Memory[0x1ed7] >= 4;
            audible += session.Machine.Audio.Count(sample => sample != 0);
            if (frame == 899)
            {
                mirror = session.Machine;
                session = RoundTrip(session, game, save);
                Observe(session.Machine);
            }
            Progress(session.Machine);
        }
        ulong elapsed = session.Machine.Rtc.Ticks - initialTicks;
        ulong expected = (session.Machine.Cycles - initialCycles) * 32768 / Gpl951xx.TimebaseHz;
        if (!grass || audible == 0 || reloads != 0 || elapsed < expected || elapsed > expected + 1)
        {
            throw new Exception($"Independent activity failed: grass={grass}, nonzero PCM={audible}, "
                + $"RTC reloads={reloads}, ticks={elapsed}, expected={expected}.");
        }
        Console.WriteLine($"PASS: independent grass gathering, nonzero audio, 60 exact restart-continuation frames, "
            + $"{elapsed / 32768.0:F6} RTC seconds and zero RTC reloads.");
        return session;
    }
}
