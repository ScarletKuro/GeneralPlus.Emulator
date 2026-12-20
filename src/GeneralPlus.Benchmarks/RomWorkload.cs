// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951xx;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Benchmarks;

/// <summary>A game, optionally resumed from a save, with its board profile applied as the desktop does.</summary>
internal static class RomWorkload
{
    public static Gpl951xx CreateMachine(string rom, string? boot, string? save)
    {
        byte[] game = File.ReadAllBytes(rom);
        var catalog = DeviceProfileCatalog.LoadDirectory(Path.Combine(AppContext.BaseDirectory, "profiles"));
        HandheldControls controls = catalog.Resolve(game, "auto");
        if (save is null)
        {
            byte[] bootImage = boot is null ? [] : File.ReadAllBytes(boot);
            // Profiles match the dump; the machine boots from the decoded image.
            var machine = new Gpl951xx(bootImage, SpiImageEncoding.Normalize(game),
                bootMode: boot is null ? BootMode.Independent : BootMode.ReferenceRom);
            controls.ConfigureHardware(machine);
            return machine;
        }

        // Work on a copy: benchmarks never modify the user's save.
        string copy = Path.Combine(Path.GetTempPath(), $"gp-benchmark-{Guid.NewGuid():N}.sav");
        File.Copy(save, copy);
        try
        {
            PersistentSession session = boot is null
                ? PersistentSession.LoadIndependent(rom, copy)
                : PersistentSession.Load(boot, rom, copy);
            controls.ConfigureHardware(session.Machine);
            if (!session.RestoreSession())
            {
                throw new InvalidDataException("The save has no resumable session.");
            }
            controls.ConfigureHardware(session.Machine);
            return session.Machine;
        }
        finally
        {
            File.Delete(copy);
        }
    }
}
