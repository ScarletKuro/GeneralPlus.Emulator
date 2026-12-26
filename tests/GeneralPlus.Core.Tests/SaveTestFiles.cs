// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Tests;

internal sealed class SaveTestFiles : IDisposable
{
    public string DirectoryPath { get; } = Path.Combine(Path.GetTempPath(), $"generalplus-save-{Guid.NewGuid():N}");
    public string RomPath => Path.Combine(DirectoryPath, "synthetic.rom");
    public string BootPath => Path.Combine(DirectoryPath, "synthetic.boot");
    public string SavePath => Path.Combine(DirectoryPath, "progress.sav");

    public SaveTestFiles()
    {
        Directory.CreateDirectory(DirectoryPath);
        var image = new byte[0x100000];
        Array.Fill(image, (byte)255);
        "GP-SPIF-HEADER--0123456789abcdef"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(0x7c), 0x9040);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(0x80), 0xee41);
        File.WriteAllBytes(RomPath, image);
        var boot = new byte[MemoryBus.BootRomSize];
        BinaryPrimitives.WriteUInt16LittleEndian(boot, 0xee41);
        BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(boot.Length - 2), 0x8000);
        File.WriteAllBytes(BootPath, boot);
    }

    public SpiSession Load(bool reference = false, string? savePath = null)
    {
        return reference
            ? SpiSession.Load(BootPath, RomPath, savePath ?? SavePath)
            : SpiSession.LoadIndependent(RomPath, savePath ?? SavePath);
    }

    /// <summary>Stores a save as the apps do.</summary>
    public void Save(SpiSession session, string? savePath = null)
    {
        AtomicFile.Write(savePath ?? SavePath, session.CreateSaveContainer(1000));
    }

    /// <summary>Stores a save without a running machine, as importers write it.</summary>
    public void SaveStorage(SpiSession session)
    {
        AtomicFile.Write(SavePath, SpiSession.CreateSave(File.ReadAllBytes(RomPath), session.Machine.Bus.Flash.Data.Span,
            session.Machine.Rtc.ExportPersistentState(), [], 1000));
    }

    public static void ProgramFlash(Gpl951xx machine, uint address, params byte[] bytes)
    {
        SpiFlash flash = machine.Bus.Flash;
        flash.Begin(6);
        flash.Begin(2);
        flash.Transfer((byte)(address >> 16));
        flash.Transfer((byte)(address >> 8));
        flash.Transfer((byte)address);
        foreach (byte value in bytes)
        {
            flash.Transfer(value);
        }
    }

    public void Dispose()
    {
        Directory.Delete(DirectoryPath, recursive: true);
    }
}
