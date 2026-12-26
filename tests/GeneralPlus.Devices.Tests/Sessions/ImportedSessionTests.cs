// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Devices.Tests.Sessions;

public sealed class ImportedSessionTests
{
    [Fact(Explicit = true)]
    public void ImportedSessionResumesAudioEntersStandbyAndWakes()
    {
        string? rom = Environment.GetEnvironmentVariable("GENERALPLUS_SESSION_ROM");
        string? source = Environment.GetEnvironmentVariable("GENERALPLUS_SESSION_SAVE");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(rom) || string.IsNullOrWhiteSpace(source),
            "Pass --environment GENERALPLUS_SESSION_ROM=<path> and --environment GENERALPLUS_SESSION_SAVE=<path> to dotnet test.");
        string game = Path.GetFullPath(rom);
        source = Path.GetFullPath(source);
        string? boot = Environment.GetEnvironmentVariable("GENERALPLUS_SESSION_BOOT");
        using var directory = new PersistenceTestDirectory();
        string save = Path.Combine(directory.Path, "import.sav");
        var originals = new Dictionary<string, byte[]>();
        foreach (string suffix in new[] { "", ".rtc", ".clock", ".resume" })
        {
            originals.Add(source + suffix, File.ReadAllBytes(source + suffix));
            File.Copy(source + suffix, save + suffix);
        }
        originals.Add(game, File.ReadAllBytes(game));
        // The bundle uses the old multi-file layout; convert it as a user would.
        string container = LegacySaveFixture.Import(boot, game, save);
        HandheldControls controls = DeviceProfileCatalog.Default.Resolve(new RomImage(originals[game]), "auto");
        Assert.True(controls == DeviceProfileCatalog.Default.Resolve(new RomImage([]), "punirunes"), "The game fingerprint selects the expected controls.");
        SpiSession session = Load();
        Assert.True(session.RestoreSession(), $"The desktop checkpoint restores: {session.LastRestoreError}");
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
        Assert.True(imported.AsSpan().SequenceEqual(expected),
            "The desktop checkpoint imports exactly, supplying destination BIOS storage when needed.");
        // Return from any care submenu to the room without modifying firmware state.
        for (int frame = 0; frame < 210; frame++)
        {
            controls.SetButton(session.Machine, 2, frame is >= 30 and < 35 or >= 90 and < 95 or >= 150 and < 155);
            session.Machine.RunFrame();
        }
        controls.Release(session.Machine);
        File.WriteAllBytes(container, session.CreateSaveContainer(2000));
        byte[] running = session.Machine.CreateCheckpoint();
        Gpl951xx mirror = session.Machine;
        session = Load();
        Assert.True(session.RestoreSession() && session.OfflineSeconds(2025) == 25,
            "A fresh session restores gameplay and matching clock metadata.");
        controls.Release(session.Machine);
        Assert.True(session.Machine.CreateCheckpoint().AsSpan().SequenceEqual(running), "Running restore is exact.");
        for (int frame = 0; frame < 60; frame++)
        {
            mirror.RunFrame();
            session.Machine.RunFrame();
            Assert.True(mirror.CreateCheckpoint().AsSpan().SequenceEqual(session.Machine.CreateCheckpoint())
                && mirror.Audio.SequenceEqual(session.Machine.Audio), "Gameplay continuation remains exact after restore.");
        }
        for (int idle = 0; idle < 3600 && !session.Machine.Sleeping; idle++)
        {
            session.Machine.RunFrame();
        }
        Assert.True(session.Machine.Sleeping, "The firmware enters natural standby.");
        File.WriteAllBytes(container, session.CreateSaveContainer(2100));
        session = Load();
        Assert.True(session.RestoreSession() && session.Machine.Sleeping, "A sleeping checkpoint restores asleep.");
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
        Assert.True(!session.Machine.Sleeping && session.Machine.Pixels.Any(pixel => (pixel & 0xffffff) != 0),
            "Holding the B button wakes restored standby into a visible screen.");
        foreach ((string path, byte[] bytes) in originals)
        {
            Assert.True(File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes), "The test preserves its source files.");
        }

        SpiSession Load()
        {
            return boot is null ? SpiSession.LoadIndependent(game, container) : SpiSession.Load(boot, game, container);
        }
    }
}
