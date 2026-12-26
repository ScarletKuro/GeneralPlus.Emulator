// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Devices.Tests.Inputs;

public sealed class SwordInputTests
{
    [Fact]
    public void ASwordChosenWhileTheLastSlidesOutGoesInAfterIt()
    {
        var machine = SyntheticMachine.Create(timerInterrupt: true);
        SwordProfile? profile = DeviceProfileCatalog.Default.Resolve(new RomImage([]), "kenshi-no-michi").Sword;
        Assert.NotNull(profile);
        var sword = new SwordInput(profile);
        sword.Reset(machine);
        var identities = new List<int>();
        ulong empty = 0;
        ulong cycles = 1000;
        Move(6);
        sword.MoveTo(0);
        sword.Sample(machine, cycles += Gpl951xx.TimebaseHz / 240);
        Assert.InRange(sword.Depth, 1, 5);

        Assert.True(sword.SelectSword(2));
        Move(4);

        // The slot stays empty in between for as long as firmware needs to notice.
        Assert.Equal([3, 0, 1], identities);
        Assert.InRange(empty, Gpl951xx.FrameCycles * 3, Gpl951xx.FrameCycles * 4);
        Assert.Equal(4, sword.Depth);

        void Move(int depth)
        {
            sword.MoveTo(depth);
            for (int step = 0; step < 60; step++)
            {
                sword.Sample(machine, cycles += Gpl951xx.TimebaseHz / 240);
                int identity = (~machine.Buttons[0] >> 3) & 3;
                if (identities.Count == 0 || identities[^1] != identity)
                {
                    identities.Add(identity);
                }
                if (identity == 0)
                {
                    empty += Gpl951xx.TimebaseHz / 240;
                }
            }
        }
    }

    [Fact]
    public void IdentityAndEncoderTrackInsertionWithdrawalAndCancellation()
    {
        var machine = SyntheticMachine.Create(timerInterrupt: true);
        var sword = new SwordInput(DeviceProfileCatalog.Default.Resolve(new RomImage([]), "kenshi-no-michi").Sword!);
        sword.Reset(machine);
        Assert.True((machine.Buttons[0] & 0x19) == 0x18 && (machine.Buttons[5] & 0x8000) == 0,
            "An empty slot releases identity contacts and rests both encoder signals low.");
        int[] identities = [3, 1, 2];
        ulong cycles = 1000;
        for (int selection = 1; selection <= 3; selection++)
        {
            Assert.True(sword.SelectSword(selection), "Each sword can be selected while withdrawn.");
            // The slot is seen empty before another sword goes in.
            cycles += Gpl951xx.FrameCycles * 3;
            sword.MoveTo(12);
            sword.Sample(machine, cycles);
            Assert.True(((~machine.Buttons[0] >> 3) & 3) == identities[selection - 1],
                "The three character selections drive their distinct physical identity contacts.");
            cycles += Gpl951xx.FrameCycles * 3;
            for (int step = 0; step < 12; step++)
            {
                sword.Sample(machine, cycles);
                cycles += Gpl951xx.TimebaseHz / 240;
            }
            Assert.True(sword.Depth == 12 && !sword.SelectSword(selection),
                "Partial insertion reaches its requested depth and prevents swapping an inserted sword.");
            sword.MoveTo(0);
            for (int step = 0; step < 12; step++)
            {
                sword.Sample(machine, cycles);
                cycles += Gpl951xx.TimebaseHz / 240;
            }
            Assert.True(sword.Depth == 0 && sword.CanChangeSword && (machine.Buttons[0] & 0x18) == 0x18,
                "Withdrawal reverses the encoder and releases the identity contacts.");
        }
        sword.MoveTo(36);
        sword.Sample(machine, cycles);
        sword.Stop();
        sword.Sample(machine, cycles + 1000);
        Assert.True(sword.CanChangeSword, "Cancelling at the entry contacts leaves the slot empty.");
        sword.MoveTo(8);
        sword.Sample(machine, cycles + 2000);
        cycles += 2000 + Gpl951xx.FrameCycles * 3;
        sword.Sample(machine, cycles);
        sword.MoveTo(0);
        sword.Sample(machine, 1000);
        sword.Sample(machine, 1000 + Gpl951xx.FrameCycles * 3);
        Assert.True(sword.Depth == 0,
            "A reset of the machine clock does not leave sensor movement waiting on an old timestamp.");
    }
}
