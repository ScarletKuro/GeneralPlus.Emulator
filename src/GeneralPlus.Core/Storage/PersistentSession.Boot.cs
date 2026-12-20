// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951xx;
using GeneralPlus.Core.External;
using System.Security.Cryptography;

namespace GeneralPlus.Core.Storage;

public sealed partial class PersistentSession
{
    /// <summary>Loads a SPI/XIP cartridge without opening or requiring a vendor boot ROM.</summary>
    /// <param name="gamePath">SPI flash image.</param>
    /// <param name="savePath">Save container to read and later write, or <see langword="null"/> for an unsaved session.</param>
    /// <returns>A session whose machine has been reset.</returns>
    public static PersistentSession LoadIndependent(string gamePath, string? savePath = null)
    {
        return LoadCore(null, gamePath, savePath, BootMode.Independent);
    }

    /// <summary>
    /// Loads a SPI/XIP cartridge held in memory, without a vendor boot ROM, for
    /// hosts that keep saves themselves: <see cref="CreateSaveContainer"/>
    /// returns each save instead of writing a file.
    /// </summary>
    /// <param name="game">SPI flash image, as the ROM file holds it.</param>
    /// <param name="saveContainer">Save container to apply, or <see langword="null"/> to start without one.</param>
    /// <returns>A session whose machine has been reset.</returns>
    public static PersistentSession LoadIndependent(byte[] game, byte[]? saveContainer)
    {
        ArgumentNullException.ThrowIfNull(game);
        return Create([], game, null, saveContainer, BootMode.Independent);
    }

    /// <param name="bootPath">Boot ROM image, or <see langword="null"/> for independent boot.</param>
    /// <param name="gamePath">SPI flash image.</param>
    /// <param name="savePath">Save to read and later write, or <see langword="null"/> for an unsaved session.</param>
    /// <param name="bootMode">Whether the machine starts from the boot ROM or the independent bootstrap.</param>
    /// <param name="legacyFiles">
    /// Read the save as legacy flash and sidecar files; only migration does.
    /// </param>
    private static PersistentSession LoadCore(string? bootPath, string gamePath, string? savePath, BootMode bootMode,
        bool legacyFiles = false)
    {
        string? boot = bootPath is null ? null : Path.GetFullPath(bootPath);
        string game = Path.GetFullPath(gamePath);
        string? save = string.IsNullOrEmpty(savePath) ? null : Path.GetFullPath(savePath);
        if (save is not null)
        {
            ProtectSources(boot, game, save);
        }

        byte[] bootImage = boot is null ? [] : ReadExact(boot, MemoryBus.BootRomSize);
        long gameSize = new FileInfo(game).Length;
        if (!SpiFlash.IsSupportedCapacity(gameSize))
        {
            throw new InvalidDataException("SPI flash images must have a power-of-two size from 1 to 32 MiB.");
        }
        byte[] sourceImage = ReadExact(game, (int)gameSize);
        if (save is not null && legacyFiles)
        {
            PersistentSession legacy = Create(bootImage, sourceImage, save, null, bootMode, reset: false);
            legacy.LoadLegacyFiles(save, legacy._originalFlash.Length);
            legacy.Machine.Reset();
            return legacy;
        }
        PersistentSession session = Create(bootImage, sourceImage, save, null, bootMode, reset: false);
        if (save is not null && File.Exists(save))
        {
            session.Apply(SaveContainer.Read(save, session._originalFlash, session._sourceHash));
        }
        session.Machine.Reset();
        return session;
    }

    /// <summary>Builds the machine for a ROM image and applies a save container held in memory, if any.</summary>
    /// <param name="bootImage">Boot ROM image, or empty for independent boot.</param>
    /// <param name="sourceImage">SPI flash image as the ROM file holds it, possibly scrambled.</param>
    /// <param name="savePath">Where file-based saves go, or <see langword="null"/>.</param>
    /// <param name="saveContainer">Save container bytes to apply, or <see langword="null"/>.</param>
    /// <param name="bootMode">Whether the machine starts from the boot ROM or the independent bootstrap.</param>
    /// <param name="reset">Reset the machine afterwards; file loading resets once its save is applied.</param>
    private static PersistentSession Create(byte[] bootImage, byte[] sourceImage, string? savePath, byte[]? saveContainer,
        BootMode bootMode, bool reset = true)
    {
        if (!SpiFlash.IsSupportedCapacity(sourceImage.Length))
        {
            throw new InvalidDataException("SPI flash images must have a power-of-two size from 1 to 32 MiB.");
        }
        byte[] sourceHash = SHA256.HashData(sourceImage);
        byte[] gameImage = SpiImageEncoding.Normalize(sourceImage);
        var machine = new Gpl951xx(bootImage, gameImage, bootMode: bootMode);
        var session = new PersistentSession(machine, savePath, gameImage, sourceHash);
        if (saveContainer is not null)
        {
            session.Apply(SaveContainer.Read(saveContainer, gameImage, sourceHash));
        }
        if (reset)
        {
            machine.Reset();
        }
        return session;
    }

    /// <summary>Loads a save's flash, RTC state, checkpoint and timestamp into the new session.</summary>
    private void Apply(SaveContents contents)
    {
        Machine.Bus.Flash.LoadPersistentImage(contents.Flash);
        Machine.Rtc.ImportPersistentState(contents.Rtc);
        _checkpoint = contents.Checkpoint;
        _savedHostSeconds = contents.HostSeconds;
        _savedRtcHash = PersistenceHash.Compute(contents.Rtc);
    }
}
