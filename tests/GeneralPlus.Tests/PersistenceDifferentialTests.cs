// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using GeneralPlus.Core.Hardware;
using GeneralPlus.Core.Storage;
using GeneralPlus.Testing;

static class PersistenceDifferentialTests
{
    public static void Run(string oraclePath)
    {
        using var directory = new PersistenceTestDirectory();
        Oracle(oraclePath, "generate", directory.Path);
        string boot = Path.Combine(directory.Path, "boot.bin");
        string game = Path.Combine(directory.Path, "game.bin");
        ulong bootHash = PersistenceHash.Compute(File.ReadAllBytes(boot));
        ulong gameHash = PersistenceHash.Compute(File.ReadAllBytes(game));
        int comparisons = 0;
        for (int seed = 0; seed < 8; seed++)
        {
            string reference = Path.Combine(directory.Path, $"reference{seed}.sav");
            string expected = Path.Combine(directory.Path, $"expected{seed}.sav");
            string managed = Path.Combine(directory.Path, $"managed{seed}.sav");
            Copy(reference, managed);
            PersistentSession session = PersistentSession.Load(boot, game, LegacySaveFixture.Import(boot, game, managed));
            if (session.OfflineSeconds(1000 + seed + 25 * 3600) != 25 * 3600UL || !session.RestoreSession())
            {
                throw new Exception($"Managed restore rejected native case {seed}: {session.LastRestoreError}");
            }

            Equal(File.ReadAllBytes(reference + ".imported"), session.Machine.CreateCheckpoint(),
                $"native-to-managed checkpoint case {seed}");
            session.SaveSession(2000);
            string native = Path.Combine(directory.Path, $"native{seed}.sav");
            LegacySaveFixture.Write(session.Machine, native, 2000);
            byte[] before = File.ReadAllBytes(native + ".resume");
            Oracle(oraclePath, "consume", boot, game, native);
            Equal(before, File.ReadAllBytes(native + ".imported"), $"managed-to-native checkpoint case {seed}");
            Continue(session.Machine);
            session.SaveSession(2000);
            string exported = managed + ".legacy";
            LegacySaveFixture.Write(session.Machine, exported, 2000);
            foreach (string suffix in new[] {"", ".rtc", ".clock", ".resume"})
            {
                Equal(File.ReadAllBytes(expected + suffix), File.ReadAllBytes(exported + suffix),
                    $"native-to-managed continuation case {seed}, file {suffix}");
                Equal(File.ReadAllBytes(native + suffix), File.ReadAllBytes(exported + suffix),
                    $"managed-to-native continuation case {seed}, file {suffix}");
                comparisons += 2;
            }

            byte[] pcm = AudioBytes(session.Machine.Audio);
            Equal(File.ReadAllBytes(expected + ".pcm"), pcm, $"native-to-managed PCM case {seed}");
            Equal(File.ReadAllBytes(native + ".pcm"), pcm, $"managed-to-native PCM case {seed}");
            comparisons += 4;
        }

        if (PersistenceHash.Compute(File.ReadAllBytes(boot)) != bootHash
            || PersistenceHash.Compute(File.ReadAllBytes(game)) != gameHash)
        {
            throw new Exception("Persistence comparison changed a source image.");
        }
        Console.WriteLine($"PASS: 8 bidirectional C++/C# persistence scenarios, {comparisons} exact file/state/PCM comparisons, "
            + "including legacy v1, IRQ/FIQ and standby continuation.");
    }

    private static void Continue(Gpl951xx machine)
    {
        machine.RunFrame();
        machine.Bus.Write(0x7b46, 0);
        machine.Bus.Write(0x7a88, 1);
        machine.AdvanceRtcSeconds(7);
        machine.Bus.Write(0x780d, 0x500a);
        machine.RunFrame();
        machine.SetButton(1, false);
        machine.SetButton(1, true);
        machine.RunFrame();
        machine.SetButton(1, false);
        machine.RunFrame();
    }

    private static byte[] AudioBytes(List<short> samples)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        foreach (short sample in samples)
        {
            writer.Write(sample);
        }
        return stream.ToArray();
    }

    private static void Copy(string source, string destination)
    {
        foreach (string suffix in new[] {"", ".rtc", ".clock", ".resume"})
        {
            File.Copy(source + suffix, destination + suffix);
        }
    }

    private static void Oracle(string executable, params string[] arguments)
    {
        var start = new ProcessStartInfo(Path.GetFullPath(executable))
        {
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }
        using Process process = Process.Start(start) ?? throw new Exception("Cannot start persistence oracle.");
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new Exception($"Persistence oracle failed with exit code {process.ExitCode}.");
        }
    }

    private static void Equal(byte[] expected, byte[] actual, string context)
    {
        if (!expected.AsSpan().SequenceEqual(actual))
        {
            int index = 0;
            while (index < Math.Min(expected.Length, actual.Length) && expected[index] == actual[index])
            {
                index++;
            }
            throw new Exception($"Persistence divergence: {context}, first byte {index}, "
                + $"native length={expected.Length}, managed length={actual.Length}.");
        }
    }
}
