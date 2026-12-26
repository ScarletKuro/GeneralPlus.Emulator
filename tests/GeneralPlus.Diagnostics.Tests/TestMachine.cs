// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Diagnostics.Traces;

namespace GeneralPlus.Diagnostics.Tests;

internal static class TestMachine
{
    public static Gpl951xx Create(string profile = "chiikawa")
    {
        var machine = new Gpl951xx(new byte[8192], new byte[0x100000]);
        Controls(profile).ConfigureHardware(machine);
        machine.Bus.Memory[0] = 0x9241; // r1 = 1
        machine.Bus.Memory[1] = 0xd319; // [0x0200] = r1 (two words)
        machine.Bus.Memory[2] = 0x0200;
        machine.Bus.Memory[3] = 0xee44; // jump backwards to word 0
        machine.Cpu.SetProgramCounter(0);
        return machine;
    }

    public static HandheldControls Controls(string profile) => DeviceProfileCatalog.LoadDirectory(
        Path.Combine(AppContext.BaseDirectory, "profiles")).Resolve(new RomImage([]), profile);

    public static TraceMetadata Metadata { get; } = new(1, "rom", null, null, "chiikawa", "profile", "script");
}
