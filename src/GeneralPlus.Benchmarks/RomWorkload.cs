// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Benchmarks;

/// <summary>A game, optionally resumed from a save, with its board profile applied as the desktop does.</summary>
internal static class RomWorkload
{
    public static Gpl951xx CreateMachine(string rom, string? boot, string? save)
    {
        var catalog = DeviceProfileCatalog.LoadDirectory(Path.Combine(AppContext.BaseDirectory, "profiles"));
        var policy = save is null ? CheckpointPolicy.ColdBoot : CheckpointPolicy.RequireResume;
        // Only the machine escapes. The benchmark cannot write through the session.
        return DeviceSession.OpenFile(catalog, "auto", rom, boot, save, policy).SpiSession.Machine;
    }
}
