// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics.CodeAnalysis;
using GeneralPlus.Core.Hardware;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

internal static class SwordInputTests
{
    public static void Run()
    {
        var machine = SyntheticMachine.Create();
        var sword = new SwordInput(DeviceProfileCatalog.Default.Resolve([], "kenshi-no-michi").Definition.Sword!);
        sword.Reset(machine);
        Expect((machine.Buttons[0] & 0x19) == 0x18 && (machine.Buttons[5] & 0x8000) == 0,
            "An empty slot releases identity contacts and rests both encoder signals low.");
        int[] identities = [3, 1, 2];
        ulong cycles = 1000;
        for (int selection = 1; selection <= 3; selection++)
        {
            Expect(sword.SelectSword(selection), "Each sword can be selected while withdrawn.");
            sword.MoveTo(12);
            sword.Sample(machine, cycles);
            Expect(((~machine.Buttons[0] >> 3) & 3) == identities[selection - 1],
                "The three character selections drive their distinct physical identity contacts.");
            cycles += Gpl951xx.FrameCycles * 3;
            for (int step = 0; step < 12; step++)
            {
                sword.Sample(machine, cycles);
                cycles += Gpl951xx.TimebaseHz / 240;
            }
            Expect(sword.Depth == 12 && !sword.SelectSword(selection),
                "Partial insertion reaches its requested depth and prevents swapping an inserted sword.");
            sword.MoveTo(0);
            for (int step = 0; step < 12; step++)
            {
                sword.Sample(machine, cycles);
                cycles += Gpl951xx.TimebaseHz / 240;
            }
            Expect(sword.Depth == 0 && sword.CanChangeSword && (machine.Buttons[0] & 0x18) == 0x18,
                "Withdrawal reverses the encoder and releases the identity contacts.");
        }
        sword.MoveTo(36);
        sword.Sample(machine, cycles);
        sword.Stop();
        sword.Sample(machine, cycles + 1000);
        Expect(sword.CanChangeSword, "Cancelling at the entry contacts leaves the slot empty.");
        sword.MoveTo(8);
        sword.Sample(machine, cycles + 2000);
        cycles += 2000 + Gpl951xx.FrameCycles * 3;
        sword.Sample(machine, cycles);
        sword.MoveTo(0);
        sword.Sample(machine, 1000);
        sword.Sample(machine, 1000 + Gpl951xx.FrameCycles * 3);
        Expect(sword.Depth == 0,
            "A reset of the machine clock does not leave sensor movement waiting on an old timestamp.");
        Console.WriteLine("PASS: sword identities, partial insertion, withdrawal and cancellation checks.");
    }

    private static void Expect([DoesNotReturnIf(false)] bool condition, string message)
    {
        if (!condition)
        {
            throw new Exception(message);
        }
    }
}
