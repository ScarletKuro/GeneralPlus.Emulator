// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Diagnostics;

/// <summary>Shared, read-only loading of a ROM and optional save; no offline clock advancement.</summary>
public sealed class DiagnosticSession
{
    /// <summary>The loaded board, whatever its chip; its save files are never written.</summary>
    public DeviceSession Device { get; }

    /// <summary>The SPI session, for checkpoints and GPL951xx diagnostics.</summary>
    /// <exception cref="NotSupportedException">The cartridge is not SPI flash.</exception>
    public SpiSession Session => Device.SpiSession;

    /// <summary>The board wiring resolved for the ROM, already configured on the machine.</summary>
    public HandheldControls Controls { get; }

    /// <summary>Whether the save's running checkpoint was restored; otherwise the game boots.</summary>
    public bool Resumed { get; }

    /// <summary>Loads a ROM with an optional save and resolves its board wiring.</summary>
    /// <param name="rom">The game image: SPI flash or NAND.</param>
    /// <param name="boot">The reference BIOS; null for independent mode.</param>
    /// <param name="save">A save container to resume from; null to boot.</param>
    /// <param name="profile">A profile id, or <c>auto</c> to detect it from the ROM.</param>
    /// <param name="profilesDirectory">Profile directory; null for the profiles beside the tool.</param>
    /// <exception cref="FileNotFoundException">The save does not exist.</exception>
    /// <exception cref="InvalidDataException">The save's checkpoint cannot be restored, or belongs to different hardware.</exception>
    public DiagnosticSession(string rom, string? boot, string? save, string profile = "auto", string? profilesDirectory = null)
    {
        if (save is not null && !File.Exists(save))
        {
            throw new FileNotFoundException("Initial save does not exist.", save);
        }
        var catalog = DeviceProfileCatalog.LoadDirectory(profilesDirectory ?? Path.Combine(AppContext.BaseDirectory, "profiles"));
        // In memory, a NAND board takes no storage from files beside the image: a run depends only on its arguments.
        byte[] game = File.ReadAllBytes(rom);
        Device = boot is null && CartridgeFile.DetectFormat(game) == CartridgeFormat.Nand
            ? DeviceSession.Open(game, catalog.Resolve(game, profile), save is null ? null : File.ReadAllBytes(save), CheckpointPolicy.Strict)
            : DeviceSession.OpenFile(catalog, profile, rom, boot, save, CheckpointPolicy.Strict);
        Controls = Device.Controls;
        Resumed = Device.Resumed;
    }
}
