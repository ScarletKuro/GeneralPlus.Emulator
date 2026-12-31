// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips;
using GeneralPlus.Core.Storage;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using Xunit;

namespace GeneralPlus.Devices.Tests;

public sealed class BoardIdentityTests
{
    private static DeviceProfile Board(ushort portB, DisplayProfile? display = null) => new()
    {
        Id = "board",
        Name = "Board",
        Buttons = new() { ["A"] = [new InputSignal { Port = "A", Bit = 0, ActiveLow = true }] },
        PortDefaults = new() { ["B"] = portB },
        Display = display ?? new DisplayProfile()
    };

    [Fact]
    public void HardwareIdentityFollowsTheBoardNotTheInstance()
    {
        Assert.Equal(Board(0xffff).HardwareIdentity, Board(0xffff).HardwareIdentity);
        Assert.NotEqual(0UL, Board(0xffff).HardwareIdentity);
        Assert.NotEqual(Board(0xffff).HardwareIdentity, Board(0xfffe).HardwareIdentity);
    }

    // Saves record the board identity, so identities must not change between releases:
    // these are the values release 3.4.0 computed for an internal-display board, an
    // external-LCD board and a sideways board, and 4.0.0 for a board with an EEPROM. A change here makes every earlier save cold-boot.
    [Theory]
    [InlineData("arcade-galaga", 0xdabe6111f1edf94dUL)]
    [InlineData("arcade-tetris", 0xb58b5bda1beb1279UL)]
    [InlineData("design-palette", 0x6cddca4762cdeefeUL)]
    [InlineData("behero", 4847900978349161023UL)]
    public void HardwareIdentitiesMatchTheReleasedOnes(string profile, ulong identity)
    {
        Assert.Equal(identity, TestMachine.Controls(profile).Definition.HardwareIdentity);
    }

    // Release 3.4.0 identified boards by the display's turn as well as its controller,
    // and its saves of sideways boards must keep resuming, so both stay in the identity.
    [Fact]
    public void HardwareIdentityIncludesTheDisplayAsReleased()
    {
        DeviceProfile upright = Board(0xffff);
        DeviceProfile turned = Board(0xffff, new DisplayProfile { Rotation = 270 });
        DeviceProfile external = Board(0xffff, new DisplayProfile { ExternalLcd = true, Width = 320, Height = 240 });

        Assert.NotEqual(upright.HardwareIdentity, turned.HardwareIdentity);
        Assert.NotEqual(upright.HardwareIdentity, external.HardwareIdentity);
    }

    // Firmware reads straps at boot and keeps them in RAM, so a session saved
    // on one board must not resume on a board strapped differently.
    [Fact]
    public void CheckpointsResumeOnlyOnTheBoardThatSavedThem()
    {
        DeviceProfile saved = Board(0xffff);
        DeviceProfile other = Board(0xfffe);
        Gpl951xx source = Machine(saved);
        source.RunFrame();
        byte[] checkpoint = source.CreateCheckpoint();

        Gpl951xx restored = Machine(other);
        Assert.True(restored.TryRestoreCheckpoint(checkpoint, out string? error), error);

        Assert.Equal(saved.HardwareIdentity, restored.BoardIdentity);
        Assert.True(saved.MatchesCheckpointHardware(restored));
        Assert.False(other.MatchesCheckpointHardware(restored));
    }

    // Checkpoints in the released layout record no board (identity zero);
    // then only display and motion-sensor presence are checked.
    [Fact]
    public void WithoutABoardIdentityOnlyDisplayAndSensorAreChecked()
    {
        Gpl951xx machine = Machine(Board(0xffff));
        machine.BoardIdentity = 0;

        Assert.True(Board(0xfffe).MatchesCheckpointHardware(machine));
    }

    private static Gpl951xx Machine(DeviceProfile profile)
    {
        var machine = new Gpl951xx(new byte[8192], new byte[0x100000]);
        new HandheldControls(profile, ChipFamily.Gpl951xx).ConfigureHardware(machine);
        machine.Bus.Memory[0] = 0xee40; // jump to itself
        machine.Cpu.SetProgramCounter(0);
        return machine;
    }
}
