// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using GeneralPlus.Devices;
using Xunit;

namespace GeneralPlus.Diagnostics.Tests;

public sealed class SessionBookmarkTests
{
    private static readonly string CardHash = new('A', 64);

    [Fact]
    public void ReopeningReturnsMachineStorageCardAndHeldInputs()
    {
        using var directory = new TemporaryDirectory();
        var session = new DiagnosticSession(ToolTests.Game(directory), boot: null, save: null, "tamagotchi-smart");
        var machine = Assert.IsType<Gpl951xx>(session.Device.Machine);
        var inputs = new DeviceInputs(machine, session.Controls);
        machine.InsertRemovableFlash(new byte[0x20000], CardHash, "card.bin");
        machine.RunFrame();
        machine.Bus.Memory[0x300] = 1;
        inputs.SetButton(0, down: true);
        ushort[] held = [.. machine.Buttons];
        SessionBookmark bookmark = session.CreateBookmark();

        machine.Bus.Memory[0x300] = 2;
        inputs.Release();
        machine.EjectRemovableFlash();
        machine.RunFrame();
        DiagnosticSession reopened = session.Reopen(bookmark);

        var restored = Assert.IsType<Gpl951xx>(reopened.Device.Machine);
        _ = new DeviceInputs(restored, reopened.Controls);
        Assert.NotEqual(held, restored.Buttons);
        bookmark.Resume(restored);
        Assert.Equal(held, restored.Buttons);
        Assert.Equal((bookmark.Frame, bookmark.ProgramCounter), (restored.Frames, restored.Cpu.ProgramCounter));
        Assert.Equal(1, restored.Bus.Memory[0x300]);
        Assert.Equal((CardHash, "card.bin"), (restored.RemovableFlashHash, restored.RemovableFlashName));
        // The session it was made in runs on where it was.
        Assert.Equal((2, bookmark.Frame + 1), (machine.Bus.Memory[0x300], machine.Frames));
    }

    [Fact]
    public void ASleepingDeviceStaysAsleep()
    {
        using var directory = new TemporaryDirectory();
        var session = new DiagnosticSession(ToolTests.Game(directory), boot: null, save: null, "monster-ball");
        var machine = Assert.IsType<Gpl951xx>(session.Device.Machine);
        var inputs = new DeviceInputs(machine, session.Controls);
        inputs.SelectAccessory(1);
        machine.RunFrame();
        // Firmware lets any change on port A wake it.
        machine.Bus.Write(0x7867, 0xffff);
        machine.Bus.Write(0x78a7, 0xffff);
        machine.Bus.Write(0x780d, 0x500a);
        Assert.True(machine.Sleeping);
        byte[] asleep = machine.CreateCheckpoint();
        SessionBookmark bookmark = session.CreateBookmark();

        IMachine restored = session.Reopen(bookmark).Device.Machine;
        _ = new DeviceInputs(restored, session.Controls);
        bookmark.Resume(restored);

        Assert.True(restored.Sleeping);
        Assert.Equal(asleep, restored.CreateCheckpoint());
        Assert.Equal(machine.Buttons, restored.Buttons);
    }

    [Fact]
    public void TheCardKeepsWhatWasWrittenToItBeforeTheBookmark()
    {
        using var directory = new TemporaryDirectory();
        var session = new DiagnosticSession(ToolTests.Game(directory), boot: null, save: null, "tamagotchi-smart");
        var machine = Assert.IsType<Gpl951xx>(session.Device.Machine);
        byte[] written = new byte[0x20000];
        written[5] = 0x42;
        // Inserted with the identity of its original image, as a card written to is.
        machine.InsertRemovableFlash(written, CardHash, "card.bin");

        var restored = Assert.IsType<Gpl951xx>(session.Reopen(session.CreateBookmark()).Device.Machine);

        Assert.NotNull(restored.RemovableFlash);
        Assert.Equal(written, restored.RemovableFlash.Data.ToArray());
        Assert.Empty(restored.PendingRemovableFlashHash);
    }

    [Fact]
    public void AChangedRomFileIsRefused()
    {
        using var directory = new TemporaryDirectory();
        string rom = ToolTests.Game(directory);
        var session = new DiagnosticSession(rom, boot: null, save: null, "tamagotchi-smart");
        SessionBookmark bookmark = session.CreateBookmark();
        byte[] changed = File.ReadAllBytes(rom);
        changed[^1] ^= 1;
        File.WriteAllBytes(rom, changed);

        Assert.Throws<InvalidDataException>(() => session.Reopen(bookmark));
    }
}
