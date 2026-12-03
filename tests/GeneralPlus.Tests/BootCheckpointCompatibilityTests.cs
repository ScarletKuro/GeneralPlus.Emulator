// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using GeneralPlus.Core.Hardware;
using GeneralPlus.Core.Storage;

internal static class BootCheckpointCompatibilityTests
{
    public static void Run(string[] arguments)
    {
        if (arguments.Length != 4)
        {
            throw new ArgumentException("Usage: --boot-checkpoint-compare ORACLE BOOT GAME GRASS_INPUT.csv");
        }
        string oracle = Path.GetFullPath(arguments[0]);
        string boot = Path.GetFullPath(arguments[1]);
        string game = Path.GetFullPath(arguments[2]);
        byte[] bootBytes = File.ReadAllBytes(boot);
        byte[] gameBytes = File.ReadAllBytes(game);
        if (PersistenceHash.Compute(bootBytes) != 0xc35bda298f01d8ae)
        {
            throw new Exception("This comparison requires the supported gpl951.bin fingerprint.");
        }
        using var directory = new PersistenceTestDirectory();
        var independent = new Gpl951xx(flashImage: gameBytes, bootMode: BootMode.Independent);
        var reference = new Gpl951xx(bootBytes, gameBytes);
        Exchange(reference, "reference-boot-entry");
        for (int frame = 0; frame < 1500; frame++)
        {
            bool held = frame >= 300 && frame % 120 >= 60 && frame % 120 < 80;
            independent.SetButton(1, held);
            reference.SetButton(1, held);
            independent.RunFrame();
            reference.RunFrame();
            if (frame % 300 == 299)
            {
                Console.WriteLine($"Cross-mode setup: {frame + 1} frames.");
            }
        }
        Expect(independent.Bus.Memory[0x1ed6] == 6 && reference.Bus.Memory[0x1ed6] == 6,
            "Both boot modes reach the main clock.");
        Exchange(independent, "independent-running");
        Exchange(reference, "reference-running");

        var events = new Queue<int[]>(File.ReadLines(arguments[3])
            .Select(line => line.Split('#')[0].Trim())
            .Where(line => line.Length != 0)
            .Select(line => line.Split(',').Select(int.Parse).ToArray())
            .OrderBy(parts => parts[0]));
        bool grass = false;
        for (int frame = 0; frame < 900; frame++)
        {
            while (events.TryPeek(out int[]? input) && input[0] == frame)
            {
                events.Dequeue();
                independent.SetButton(input[1], input[2] != 0);
            }
            independent.RunFrame();
            grass |= independent.Bus.Memory[0x1ed6] == 15 && independent.Bus.Memory[0x1ed7] >= 4;
        }
        Expect(grass, "The cross-mode activity checkpoint reaches grass gathering.");
        Exchange(independent, "independent-minigame");
        for (int frame = 900; frame < 2100; frame++)
        {
            while (events.TryPeek(out int[]? input) && input[0] == frame)
            {
                events.Dequeue();
                independent.SetButton(input[1], input[2] != 0);
            }
            independent.RunFrame();
            if (frame % 600 == 599)
            {
                Console.WriteLine($"Cross-mode activity: frame {independent.Frames}.");
            }
        }
        independent.SetButton(0, false);
        independent.SetButton(1, false);
        independent.SetButton(2, false);
        for (int idle = 0; idle < 3600 && !independent.Sleeping; idle++)
        {
            independent.RunFrame();
            if (idle % 600 == 599)
            {
                Console.WriteLine($"Cross-mode standby wait: frame {independent.Frames}.");
            }
        }
        Expect(independent.Sleeping, "The cross-mode standby checkpoint is naturally asleep.");
        Exchange(independent, "independent-standby");
        Expect(File.ReadAllBytes(boot).AsSpan().SequenceEqual(bootBytes)
            && File.ReadAllBytes(game).AsSpan().SequenceEqual(gameBytes), "Source ROMs remain unchanged.");
        Console.WriteLine("PASS: reference/independent/native checkpoint exchange, exact 60-frame state and PCM "
            + "continuation in running, minigame and standby states, and reference cold boot.");

        void Exchange(Gpl951xx source, string name)
        {
            string save = Path.Combine(directory.Path, name + ".sav");
            byte[] original = source.CreateCheckpoint();
            File.WriteAllBytes(save, source.Bus.Flash.Data.ToArray());
            File.WriteAllBytes(save + ".resume", original);
            PersistentSession managedReference = PersistentSession.Load(boot, game,
                GeneralPlus.Testing.LegacySaveFixture.Import(boot, game, save, ".reference"));
            Expect(managedReference.RestoreSession(), "Managed reference imports " + name);
            byte[] normalized = managedReference.Machine.CreateCheckpoint();
            EqualRuntime(original, normalized);
            Native(0);
            Expect(File.ReadAllBytes(save + ".imported").AsSpan().SequenceEqual(normalized),
                "C++ imports the same native layout and restores the destination BIOS: " + name);
            PersistentSession managedIndependent = PersistentSession.LoadIndependent(game,
                GeneralPlus.Testing.LegacySaveFixture.Import(null, game, save, ".independent"));
            Expect(managedIndependent.RestoreSession()
                && managedIndependent.Machine.CreateCheckpoint().AsSpan().SequenceEqual(normalized),
                "Independent imports the native reference checkpoint exactly: " + name);
            // Exercise native import of an independent-produced file as well.
            GeneralPlus.Testing.LegacySaveFixture.Write(managedIndependent.Machine, save, 2000);
            Native(60);
            for (int frame = 0; frame < 60; frame++)
            {
                managedReference.Machine.RunFrame();
                managedIndependent.Machine.RunFrame();
                Expect(managedReference.Machine.CreateCheckpoint().AsSpan()
                    .SequenceEqual(managedIndependent.Machine.CreateCheckpoint())
                    && managedReference.Machine.Audio.SequenceEqual(managedIndependent.Machine.Audio),
                    "Managed cross-mode continuation matches: " + name);
            }
            Expect(File.ReadAllBytes(save + ".resume").AsSpan()
                .SequenceEqual(managedIndependent.Machine.CreateCheckpoint()), "Native continuation matches: " + name);
            using (var pcm = new BinaryReader(File.OpenRead(save + ".pcm")))
            {
                foreach (short sample in managedIndependent.Machine.Audio)
                {
                    Expect(pcm.ReadInt16() == sample, "Native PCM matches: " + name);
                }
                Expect(pcm.BaseStream.Position == pcm.BaseStream.Length, "Native PCM length matches.");
            }
            managedReference.Machine.Reset();
            Expect(managedReference.Machine.Cpu.ProgramCounter == 0x8000
                && managedReference.Machine.Bus.Read(0x8000) == (ushort)(bootBytes[0] | (bootBytes[1] << 8)),
                "Cross-mode restore preserves reference cold boot.");
            Console.WriteLine($"PASS: {name}, frame {source.Frames}, both managed modes and C++.");

            void Native(int frames)
            {
                var start = new ProcessStartInfo(oracle)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true
                };
                foreach (string argument in new[] { "exchange", boot, game, save, frames.ToString() })
                {
                    start.ArgumentList.Add(argument);
                }
                using Process process = Process.Start(start)!;
                string error = process.StandardError.ReadToEnd();
                process.WaitForExit();
                Expect(process.ExitCode == 0, $"Native exchange succeeds: {name}, exit {process.ExitCode:x8}: {error}");
            }
        }
    }

    private static void EqualRuntime(byte[] source, byte[] destination)
    {
        // Native checkpoints include boot ROM storage. Only that immutable
        // region and the payload checksum may change when supplying a BIOS.
        const int bootOffset = Gpl951xx.CheckpointHeaderSize + 162 + 0x8000 * 2;
        byte[] expected = (byte[])source.Clone();
        destination.AsSpan(bootOffset, MemoryBus.BootRomSize).CopyTo(expected.AsSpan(bootOffset));
        destination.AsSpan(36, 8).CopyTo(expected.AsSpan(36));
        Expect(expected.AsSpan().SequenceEqual(destination), "Every runtime field survives the boot-mode change.");
    }

    private static void Expect(bool condition, string message)
    {
        if (!condition)
        {
            throw new Exception(message);
        }
    }
}
