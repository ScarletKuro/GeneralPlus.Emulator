// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Hardware;
using System.Security.Cryptography;

namespace GeneralPlus.Core.Storage;

public sealed partial class PersistentSession
{
    /// <summary>Loads a SPI/XIP cartridge without opening or requiring a vendor boot ROM.</summary>
    public static PersistentSession LoadIndependent(string gamePath, string? savePath = null)
    {
        return LoadCore(null, gamePath, savePath, BootMode.Independent);
    }

    private static PersistentSession LoadCore(string? bootPath, string gamePath, string? savePath, BootMode bootMode)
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
        byte[] sourceHash = SHA256.HashData(sourceImage);
        byte[] gameImage = SpiImageEncoding.Normalize(sourceImage);
        var machine = new Gpl951xx(bootImage, gameImage, bootMode: bootMode);
        var session = new PersistentSession(machine, save, gameImage, sourceHash);
        if (save is not null)
        {
            if (File.Exists(save) && SaveContainer.IsContainer(save))
            {
                SaveContents contents = SaveContainer.Read(save, gameImage, sourceHash);
                machine.Bus.Flash.LoadPersistentImage(contents.Flash);
                machine.Rtc.ImportPersistentState(contents.Rtc);
                session._checkpoint = contents.Checkpoint;
                session._savedHostSeconds = contents.HostSeconds;
                session._savedRtcHash = PersistenceHash.Compute(contents.Rtc);
            }
            else
            {
                session.LoadLegacyFiles(save, gameImage.Length);
            }
        }

        machine.Reset();
        return session;
    }
}
