// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Storage;
using Xunit;

namespace GeneralPlus.Hosting.Tests;

/// <summary>Saves of a running game told apart by a word in RAM that the game leaves alone.</summary>
internal static class SaveMarker
{
    private const int Address = 0x1000;

    public static byte[] Create(byte[] rom, ushort marker)
    {
        SpiSession session = SpiSession.LoadIndependent(new RomImage(rom), null);
        session.Machine.RunFrame();
        session.Machine.Bus.Memory[Address] = marker;
        return session.CreateSaveContainer(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    }

    public static ushort Read(byte[] rom, byte[] container)
    {
        SpiSession session = SpiSession.LoadIndependent(new RomImage(rom), container);
        Assert.True(session.RestoreSession(), session.LastRestoreError);
        return session.Machine.Bus.Memory[Address];
    }
}
