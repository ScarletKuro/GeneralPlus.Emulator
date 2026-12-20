// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951xx;
using GeneralPlus.Core.Storage;

internal static partial class IndependentBootRomTests
{
    public static void Run(string[] arguments)
    {
        if (arguments.Length != 2)
        {
            throw new ArgumentException("Usage: --independent-rom-test GAME_ROM GRASS_INPUT.csv");
        }
        string game = Path.GetFullPath(arguments[0]);
        ulong sourceHash = PersistenceHash.Compute(File.ReadAllBytes(game));
        using var directory = new PersistenceTestDirectory();
        string save = Path.Combine(directory.Path, "independent.sav");
        PersistentSession session = PersistentSession.LoadIndependent(game, save);
        for (int frame = 0; frame < 1500; frame++)
        {
            if (frame >= 300 && frame < 1500 && frame % 120 == 60)
            {
                session.Machine.SetButton(1, true);
            }
            if (frame >= 300 && frame < 1500 && frame % 120 == 80)
            {
                session.Machine.SetButton(1, false);
            }
            session.Machine.RunFrame();
            Progress(session.Machine);
        }
        if (session.Machine.Bus.Memory[0x1ed6] != 6)
        {
            throw new Exception($"Independent setup did not reach the main clock: app="
                + $"{session.Machine.Bus.Memory[0x1ed6]:x4},{session.Machine.Bus.Memory[0x1ed7]:x4}.");
        }
        Console.WriteLine("Independent startup completed setup and reached the main clock without a vendor BIOS.");
        session = Activity(session, game, save, arguments[1]);
        session = Standby(session, game, save);
        if (PersistenceHash.Compute(File.ReadAllBytes(game)) != sourceHash)
        {
            throw new Exception("Independent replay changed a source game image.");
        }
        Console.WriteLine($"PASS: {session.Machine.Frames} independent BIOS frames through setup, grass gathering, "
            + "running/sleeping checkpoint restarts and visible held-center wake. No vendor BIOS or user save was opened.");
    }

    private static PersistentSession RoundTrip(PersistentSession session, string game, string save)
    {
        session.SaveSession(1000 + (long)session.Machine.Frames);
        byte[] expected = session.Machine.CreateCheckpoint();
        PersistentSession reopened = PersistentSession.LoadIndependent(game, save);
        if (!reopened.RestoreSession() || !reopened.Machine.CreateCheckpoint().AsSpan().SequenceEqual(expected))
        {
            throw new Exception($"Independent ROM checkpoint did not restore exactly: {reopened.LastRestoreError}");
        }
        return reopened;
    }

    private static void Progress(Gpl951xx machine)
    {
        if (machine.Frames % 300 == 0)
        {
            Console.WriteLine($"Independent ROM frames: {machine.Frames}, "
                + $"app={machine.Bus.Memory[0x1ed6]:x4},{machine.Bus.Memory[0x1ed7]:x4}");
        }
    }
}
