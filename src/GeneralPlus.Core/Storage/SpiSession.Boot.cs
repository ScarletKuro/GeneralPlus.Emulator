// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.External;
using System.Security.Cryptography;

namespace GeneralPlus.Core.Storage;

public sealed partial class SpiSession
{
    /// <summary>Loads a SPI/XIP cartridge without opening or requiring a vendor boot ROM.</summary>
    /// <param name="gamePath">SPI flash image.</param>
    /// <param name="savePath">Save container to read and later write, or <see langword="null"/> for an unsaved session.</param>
    /// <returns>A session whose machine has been reset.</returns>
    public static SpiSession LoadIndependent(string gamePath, string? savePath = null)
    {
        return LoadFile(new CartridgeFile(gamePath), null, savePath);
    }

    /// <summary>
    /// Loads a SPI/XIP cartridge held in memory, without a vendor boot ROM, for
    /// hosts that keep saves themselves: <see cref="CreateSaveContainer"/>
    /// returns each save instead of writing a file.
    /// </summary>
    /// <param name="game">SPI flash image, as the ROM file holds it.</param>
    /// <param name="saveContainer">Save container to apply, or <see langword="null"/> to start without one.</param>
    /// <param name="fingerprint">The image's hashes where they are known, or <see langword="null"/>.</param>
    /// <returns>A session whose machine has been reset.</returns>
    public static SpiSession LoadIndependent(byte[] game, byte[]? saveContainer, RomFingerprint? fingerprint = null)
    {
        ArgumentNullException.ThrowIfNull(game);
        return Create([], game, null, saveContainer, BootMode.Independent, fingerprint: fingerprint);
    }

    /// <summary>Loads a cartridge held in memory that boots through the reference boot ROM; otherwise as <see cref="LoadIndependent(byte[], byte[], RomFingerprint)"/>.</summary>
    /// <param name="bootRom">Boot ROM image.</param>
    /// <param name="game">SPI flash image, as the ROM file holds it.</param>
    /// <param name="saveContainer">Save container to apply, or <see langword="null"/> to start without one.</param>
    /// <param name="fingerprint">The image's hashes where they are known, or <see langword="null"/>.</param>
    /// <exception cref="InvalidDataException">The boot ROM has the wrong size, or the save does not fit the game.</exception>
    public static SpiSession Load(byte[] bootRom, byte[] game, byte[]? saveContainer, RomFingerprint? fingerprint = null)
    {
        ArgumentNullException.ThrowIfNull(game);
        if (bootRom.Length != MemoryBus.BootRomSize)
        {
            throw new InvalidDataException($"The boot ROM must have {MemoryBus.BootRomSize} bytes.");
        }
        return Create(bootRom, game, null, saveContainer, BootMode.ReferenceRom, fingerprint: fingerprint);
    }

    /// <summary>Builds a save container from its parts, for importing saves from other formats.</summary>
    /// <param name="game">SPI flash image, as the ROM file holds it.</param>
    /// <param name="flash">Current flash contents.</param>
    /// <param name="rtc">Persistent state of the real-time clock.</param>
    /// <param name="checkpoint">Checkpoint of the running machine, or empty.</param>
    /// <param name="hostSeconds">Host time of the save in Unix seconds, or <see langword="null"/> when unknown.</param>
    /// <param name="bootRom">The BIOS the saved game was started from, or empty.</param>
    /// <remarks>Only sizes are checked here; loading the container validates its contents.</remarks>
    /// <exception cref="InvalidDataException">A part has the wrong size.</exception>
    public static byte[] CreateSave(byte[] game, ReadOnlySpan<byte> flash, ReadOnlySpan<byte> rtc,
        ReadOnlySpan<byte> checkpoint, long? hostSeconds, ReadOnlySpan<byte> bootRom = default)
    {
        return SaveContainer.Encode(SpiImageEncoding.Normalize(game), flash, rtc, checkpoint.ToArray(), hostSeconds,
            SHA256.HashData(game), SaveOwner.BootIdentity(bootRom));
    }

    /// <summary>
    /// The <see cref="SaveOwner.BootIdentity"/> of the BIOS held by a container's checkpoint, or null
    /// without a readable checkpoint.
    /// </summary>
    internal static ulong? CheckpointBootIdentity(byte[] game, byte[] saveContainer)
    {
        try
        {
            // Never reset, so this also reads the saves of images only a BIOS can start.
            SpiSession session = Create([], game, null, saveContainer, BootMode.ReferenceRom, reset: false);
            return session._checkpoint is { Length: > 0 } checkpoint
                ? SaveOwner.BootIdentity(session.Machine.ReadCheckpointBootRom(checkpoint))
                : null;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or ArgumentException or OverflowException)
        {
            return null;
        }
    }

    /// <summary>Opens the identified cartridge with a file-backed save and optional reference boot ROM.</summary>
    public static SpiSession LoadFile(CartridgeFile cartridge, string? bootPath, string? savePath)
    {
        string? boot = bootPath is null ? null : Path.GetFullPath(bootPath);
        string? save = string.IsNullOrEmpty(savePath) ? null : Path.GetFullPath(savePath);
        if (save is not null)
        {
            ProtectSources(boot, cartridge.SourcePath, save);
        }

        byte[] bootImage = boot is null ? [] : ReadExact(boot, MemoryBus.BootRomSize);
        BootMode mode = boot is null ? BootMode.Independent : BootMode.ReferenceRom;
        SpiSession session = Create(bootImage, cartridge.Image, save, null, mode, reset: false);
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
    /// <param name="fingerprint">The source image's hashes where they are known, or <see langword="null"/>.</param>
    private static SpiSession Create(byte[] bootImage, byte[] sourceImage, string? savePath, byte[]? saveContainer,
        BootMode bootMode, bool reset = true, RomFingerprint? fingerprint = null)
    {
        if (!SpiFlash.IsSupportedCapacity(sourceImage.Length))
        {
            throw new InvalidDataException("SPI flash images must have a power-of-two size from 1 to 32 MiB.");
        }
        byte[] sourceHash = RomFingerprint.Sha256Of(sourceImage, fingerprint);
        byte[] gameImage = SpiImageEncoding.Normalize(sourceImage);
        var machine = new Gpl951xx(bootImage, gameImage, bootMode: bootMode);
        var session = new SpiSession(machine, savePath, gameImage, sourceHash, SaveOwner.BootIdentity(bootImage));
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

    /// <summary>
    /// Erases part of the flash and restarts the machine, for an image that holds data its
    /// device wrote. The image stays the reference for saves, which record the change.
    /// </summary>
    /// <param name="offset">First byte to erase.</param>
    /// <param name="length">Number of bytes to erase.</param>
    public void EraseFlash(int offset, int length)
    {
        byte[] flash = Machine.Bus.Flash.Data.ToArray();
        flash.AsSpan(offset, length).Fill(byte.MaxValue);
        Machine.Bus.Flash.LoadPersistentImage(flash);
        Machine.Reset();
    }

    /// <summary>Loads a save's flash, RTC state, checkpoint and timestamp into the new session.</summary>
    private void Apply(SaveContents contents)
    {
        HasSave = true;
        Machine.Bus.Flash.LoadPersistentImage(contents.Flash);
        Machine.Rtc.ImportPersistentState(contents.Rtc);
        _checkpoint = contents.Checkpoint;
        _savedHostSeconds = contents.HostSeconds;
        _savedRtcHash = PersistenceHash.Compute(contents.Rtc);
    }
}
