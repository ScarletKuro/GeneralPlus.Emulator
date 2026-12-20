// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics.CodeAnalysis;
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl951xx;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

internal static class PunirunesSessionTests
{
    public static void Run(string[] arguments)
    {
        if (arguments.Length is < 2 or > 3)
        {
            throw new ArgumentException("Usage: --punirunes-session-test GAME SAVE_BUNDLE [BOOT_ROM]");
        }
        string game = Path.GetFullPath(arguments[0]);
        string source = Path.GetFullPath(arguments[1]);
        string? boot = arguments.Length == 3 ? Path.GetFullPath(arguments[2]) : null;
        using var directory = new PersistenceTestDirectory();
        string save = Path.Combine(directory.Path, "punirunes.sav");
        var originals = new Dictionary<string, byte[]>();
        foreach (string suffix in new[] { "", ".rtc", ".clock", ".resume" })
        {
            originals.Add(source + suffix, File.ReadAllBytes(source + suffix));
            File.Copy(source + suffix, save + suffix);
        }
        originals.Add(game, File.ReadAllBytes(game));
        // The bundle uses the old multi-file layout; convert it as a user would.
        string container = GeneralPlus.Testing.LegacySaveFixture.Import(boot, game, save);
        HandheldControls controls = DeviceProfileCatalog.Default.Resolve(originals[game], "auto");
        Expect(controls == DeviceProfileCatalog.Default.Resolve([], "punirunes"), "The game fingerprint selects Punirunes controls.");
        PersistentSession session = Load();
        Expect(session.RestoreSession(), $"The desktop checkpoint restores: {session.LastRestoreError}");
        controls.Release(session.Machine);
        byte[] imported = session.Machine.CreateCheckpoint();
        byte[] expected = (byte[])originals[source + ".resume"].Clone();
        const int bootOffset = Gpl951xx.CheckpointHeaderSize + 162 + 0x8000 * 2;
        if (boot is not null && expected.AsSpan(bootOffset, MemoryBus.BootRomSize).IndexOfAnyExcept((byte)0) < 0)
        {
            imported.AsSpan(bootOffset, MemoryBus.BootRomSize).CopyTo(expected.AsSpan(bootOffset));
            BinaryPrimitives.WriteUInt64LittleEndian(expected.AsSpan(36),
                PersistenceHash.Compute(expected.AsSpan(Gpl951xx.CheckpointHeaderSize)));
        }
        Expect(imported.AsSpan().SequenceEqual(expected),
            "The desktop checkpoint imports exactly, supplying destination BIOS storage when needed.");
        // Return from any care submenu to the room without modifying firmware state.
        for (int frame = 0; frame < 210; frame++)
        {
            controls.SetButton(session.Machine, 2, frame is >= 30 and < 35 or >= 90 and < 95 or >= 150 and < 155);
            session.Machine.RunFrame();
        }
        controls.Release(session.Machine);
        session.SaveSession(2000);
        byte[] running = session.Machine.CreateCheckpoint();
        Gpl951xx mirror = session.Machine;
        session = Load();
        Expect(session.RestoreSession() && session.OfflineSeconds(2025) == 25,
            "A fresh session restores gameplay and matching clock metadata.");
        controls.Release(session.Machine);
        Expect(session.Machine.CreateCheckpoint().AsSpan().SequenceEqual(running), "Running restore is exact.");
        for (int frame = 0; frame < 60; frame++)
        {
            mirror.RunFrame();
            session.Machine.RunFrame();
            Expect(mirror.CreateCheckpoint().AsSpan().SequenceEqual(session.Machine.CreateCheckpoint())
                && mirror.Audio.SequenceEqual(session.Machine.Audio), "Gameplay continuation remains exact after restore.");
        }
        for (int idle = 0; idle < 3600 && !session.Machine.Sleeping; idle++)
        {
            session.Machine.RunFrame();
            if (idle % 600 == 599)
            {
                Console.WriteLine($"Punirunes standby wait: frame {session.Machine.Frames}.");
            }
        }
        Expect(session.Machine.Sleeping, "The firmware enters natural standby.");
        ulong sleepingFrame = session.Machine.Frames;
        session.SaveSession(2100);
        session = Load();
        Expect(session.RestoreSession() && session.Machine.Sleeping, "A sleeping checkpoint restores asleep.");
        controls.Release(session.Machine);
        controls.SetButton(session.Machine, 1, true);
        for (int frame = 0; frame < 90; frame++)
        {
            session.Machine.RunFrame();
        }
        controls.Release(session.Machine);
        for (int frame = 0; frame < 90; frame++)
        {
            session.Machine.RunFrame();
        }
        Expect(!session.Machine.Sleeping && session.Machine.Pixels.Any(pixel => (pixel & 0xffffff) != 0),
            "Holding the B button wakes restored standby into a visible screen.");
        foreach ((string path, byte[] bytes) in originals)
        {
            Expect(File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes), "The test preserves its source files.");
        }
        Console.WriteLine($"PASS: Punirunes desktop save import, exact 60-frame gameplay/PCM continuation, "
            + $"natural standby at frame {sleepingFrame}, sleeping restore and held-B wake ({session.Machine.BootMode}).");

        PersistentSession Load()
        {
            return boot is null ? PersistentSession.LoadIndependent(game, container) : PersistentSession.Load(boot, game, container);
        }
    }

    private static void Expect([DoesNotReturnIf(false)] bool condition, string message)
    {
        if (!condition)
        {
            throw new Exception(message);
        }
    }
}
