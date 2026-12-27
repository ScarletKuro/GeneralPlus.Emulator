// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl951;

public sealed partial class IndependentBootRomTests
{
    [Fact(Explicit = true)]
    public void IndependentBootReplaysActivityRestoresStandbyAndWakes()
    {
        string? rom = Environment.GetEnvironmentVariable("GENERALPLUS_INDEPENDENT_ROM");
        string? script = Environment.GetEnvironmentVariable("GENERALPLUS_INDEPENDENT_INPUT");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(rom) || string.IsNullOrWhiteSpace(script),
            "Pass --environment GENERALPLUS_INDEPENDENT_ROM=<path> and --environment GENERALPLUS_INDEPENDENT_INPUT=<path> to dotnet test.");
        string game = Path.GetFullPath(rom);
        ulong sourceHash = PersistenceHash.Compute(File.ReadAllBytes(game));
        using var directory = new PersistenceTestDirectory();
        string save = Path.Combine(directory.Path, "independent.sav");
        SpiSession session = SpiSession.LoadFile(new CartridgeFile(game), null, save);
        for (int frame = 0; frame < 1500; frame++)
        {
            if (frame >= 300 && frame % 120 == 60)
            {
                session.Machine.SetButton(1, true);
            }
            if (frame >= 300 && frame % 120 == 80)
            {
                session.Machine.SetButton(1, false);
            }
            session.Machine.RunFrame();
        }
        Assert.Equal(6, session.Machine.Bus.Memory[0x1ed6]);
        session = Activity(session, game, save, script);
        Standby(session, game, save);
        Assert.Equal(sourceHash, PersistenceHash.Compute(File.ReadAllBytes(game)));
    }

    private static SpiSession RoundTrip(SpiSession session, string game, string save)
    {
        AtomicFile.Write(save, session.CreateSaveContainer(1000 + (long)session.Machine.Frames));
        byte[] expected = session.Machine.CreateCheckpoint();
        SpiSession reopened = SpiSession.LoadFile(new CartridgeFile(game), null, save);
        Assert.True(reopened.RestoreSession(), reopened.LastRestoreError);
        Assert.Equal(expected, reopened.Machine.CreateCheckpoint());
        return reopened;
    }
}
