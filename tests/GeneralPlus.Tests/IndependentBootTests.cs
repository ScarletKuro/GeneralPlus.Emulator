// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics.CodeAnalysis;
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl951xx;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Storage;

internal static class IndependentBootTests
{
    private static int _checks;

    public static void Run()
    {
        byte[] game = CreateGame();
        ulong sourceHash = PersistenceHash.Compute(game);
        var machine = new Gpl951xx(flashImage: game, bootMode: BootMode.Independent);
        Expect(machine is { BootMode: BootMode.Independent, Cpu.ProgramCounter: 0x9040 },
            "Independent boot enters the cartridge header's entry point.");
        Expect(machine.Cpu.State.Registers[0] == 0x27ff && machine.Cpu.State is { EnableIrq: 0, EnableFiq: 0 } && machine.Cycles == 0,
            "Independent boot supplies a stack with interrupts off, without vendor instruction timing.");
        Expect(machine.Bus.Memory[0x15] == 0 && machine.Bus.Memory[0x4] == 0,
            "Independent boot does not clone vendor scratch RAM or a boot handoff snapshot.");
        machine.RunFrame();
        Expect(machine is { Frames: 1, Cpu.ProgramCounter: 0x9040 },
            "Synthetic XIP code executes without a vendor BIOS.");
        byte[] checkpoint = machine.CreateCheckpoint();
        var restored = new Gpl951xx(flashImage: game, bootMode: BootMode.Independent);
        Expect(restored.TryRestoreCheckpoint(checkpoint, out _) && restored.CreateCheckpoint().AsSpan().SequenceEqual(checkpoint),
            "Independent checkpoints round trip in the native format.");
        Expect(BinaryPrimitives.ReadUInt32LittleEndian(checkpoint.AsSpan(8)) == 11
            && BinaryPrimitives.ReadUInt64LittleEndian(checkpoint.AsSpan(12))
                == PersistenceHash.Compute(game, 0xc35bda298f01d8ae),
            "Both BIOS modes share checkpoint version 11 and the supported gpl951.bin fingerprint.");
        Expect(machine.Bus.Memory.AsSpan(0x8000, 4096).IndexOfAnyExcept((ushort)0) < 0,
            "Independent startup has no invented BIOS image or identity marker in memory.");
        var legacyBoot = new byte[MemoryBus.BootRomSize];
        Array.Fill(legacyBoot, byte.MaxValue);
        "GeneralPlus independent SPI/XIP boot v1"u8.CopyTo(legacyBoot);
        BinaryPrimitives.WriteUInt16LittleEndian(legacyBoot.AsSpan(8190), 0x8000);
        byte[] legacyCheckpoint = (byte[])checkpoint.Clone();
        BinaryPrimitives.WriteUInt64LittleEndian(legacyCheckpoint.AsSpan(12),
            PersistenceHash.Compute(game, PersistenceHash.Compute(legacyBoot)));
        Expect(!restored.TryRestoreCheckpoint(legacyCheckpoint, out _)
            && restored.CreateCheckpoint().AsSpan().SequenceEqual(checkpoint),
            "Older independent identities are rejected without changing the running state.");
        machine.RunFrame();
        restored.RunFrame();
        Expect(restored.CreateCheckpoint().AsSpan().SequenceEqual(machine.CreateCheckpoint())
            && restored.Audio.SequenceEqual(machine.Audio), "Independent restore continues deterministically.");
        var reference = new Gpl951xx(new byte[MemoryBus.BootRomSize], game);
        Expect(!reference.TryRestoreCheckpoint(checkpoint, out _), "An unrelated BIOS fingerprint still rejects an independent checkpoint.");
        Expect(!restored.TryRestoreCheckpoint(reference.CreateCheckpoint(), out _), "Independent mode rejects an unrelated BIOS fingerprint.");
        machine.Bus.Memory[0x50] = 0x1234;
        machine.Reset();
        Expect(machine.Cpu.ProgramCounter == 0x9040 && machine.Bus.Memory[0x50] == 0,
            "Cold boot reruns independent header loading after resetting RAM.");
        machine.Cpu.SetProgramCounter(0x8000);
        Throws<NotSupportedException>(machine.RunFrame, "Unsupported runtime BIOS services fail explicitly.");
        Throws<ArgumentException>(() => new Gpl951xx(new byte[MemoryBus.BootRomSize], game, bootMode: BootMode.Independent),
            "Independent mode refuses supplied vendor BIOS bytes.");
        Throws<InvalidDataException>(() => new Gpl951xx(bootMode: BootMode.Independent), "Independent mode requires a cartridge.");

        byte[] invalid = (byte[])game.Clone();
        invalid[0] ^= 1;
        Throws<NotSupportedException>(() => new Gpl951xx(flashImage: invalid, bootMode: BootMode.Independent), "Images without the SPI signature are unsupported.");
        invalid = (byte[])game.Clone();
        invalid[0x20] ^= 1;
        Throws<InvalidDataException>(() => new Gpl951xx(flashImage: invalid, bootMode: BootMode.Independent), "Mismatched verification words reject.");
        foreach (uint entry in new uint[] { 0, 0x8000, 0x903f, 0x400000, uint.MaxValue })
        {
            invalid = (byte[])game.Clone();
            BinaryPrimitives.WriteUInt32LittleEndian(invalid.AsSpan(0x7c), entry);
            Throws<InvalidDataException>(() => new Gpl951xx(flashImage: invalid, bootMode: BootMode.Independent), "Unmapped entry rejects.");
        }

        using var directory = new PersistenceTestDirectory();
        string gamePath = Path.Combine(directory.Path, "game.bin");
        string savePath = Path.Combine(directory.Path, "independent.sav");
        File.WriteAllBytes(gamePath, game);
        Throws<ArgumentNullException>(() => PersistentSession.Load(null!, gamePath),
            "Reference ROM loading still requires an explicit boot path.");
        PersistentSession session = PersistentSession.LoadIndependent(gamePath, savePath);
        session.Machine.RunFrame();
        session.SaveSession(1000);
        PersistentSession reopened = PersistentSession.LoadIndependent(gamePath, savePath);
        Expect(reopened.RestoreSession() && reopened.Machine.Frames == 1 && reopened.OfflineSeconds(1025) == 25,
            "File-backed save, restore and time-away work without any boot ROM file.");
        Throws<ArgumentException>(() => PersistentSession.LoadIndependent(gamePath, gamePath), "Source-image protection also applies to independent mode.");
        Expect(!File.Exists(Path.Combine(directory.Path, "gpl951.bin"))
            && PersistenceHash.Compute(File.ReadAllBytes(gamePath)) == sourceHash
            && PersistenceHash.Compute(game) == sourceHash, "Independent mode preserves sources and creates no vendor BIOS file.");
        Console.WriteLine($"PASS: {_checks} independent boot/header/persistence checks without a vendor BIOS.");
    }

    private static byte[] CreateGame()
    {
        var game = new byte[SpiFlash.Capacity];
        Array.Fill(game, byte.MaxValue);
        "GP-SPIF-HEADER--0123456789abcdef"u8.CopyTo(game);
        BinaryPrimitives.WriteUInt32LittleEndian(game.AsSpan(0x7c), 0x9040);
        BinaryPrimitives.WriteUInt16LittleEndian(game.AsSpan(0x80), 0xee41);
        return game;
    }

    private static void Expect([DoesNotReturnIf(false)] bool condition, string message)
    {
        if (!condition)
        {
            throw new Exception(message);
        }
        _checks++;
    }

    private static void Throws<T>(Action action, string message) where T : Exception
    {
        try
        {
            action();
        }
        catch (T)
        {
            _checks++;
            return;
        }
        throw new Exception(message);
    }
}
