// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Storage;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl951;

public sealed class IndependentBootTests
{
    [Fact]
    public void IndependentBootAndCheckpointRestorePreserveExecution()
    {
        byte[] game = CreateGame();
        var machine = new Gpl951xx(flashImage: game, bootMode: BootMode.Independent);
        Assert.True(machine is { BootMode: BootMode.Independent, Cpu.ProgramCounter: 0x9040 },
            "Independent boot enters the cartridge header's entry point.");
        Assert.True(machine.Cpu.State.Registers[0] == 0x27ff && machine.Cpu.State is { EnableIrq: 0, EnableFiq: 0 } && machine.Cycles == 0,
            "Independent boot supplies a stack with interrupts off, without vendor instruction timing.");
        Assert.True(machine.Bus.Memory[0x15] == 0 && machine.Bus.Memory[0x4] == 0,
            "Independent boot does not clone vendor scratch RAM or a boot handoff snapshot.");
        machine.RunFrame();
        Assert.True(machine is { Frames: 1, Cpu.ProgramCounter: 0x9040 },
            "Synthetic XIP code executes without a vendor BIOS.");
        byte[] checkpoint = machine.CreateCheckpoint();
        var restored = new Gpl951xx(flashImage: game, bootMode: BootMode.Independent);
        Assert.True(restored.TryRestoreCheckpoint(checkpoint, out _) && restored.CreateCheckpoint().AsSpan().SequenceEqual(checkpoint),
            "Independent checkpoints round trip in the native format.");
        Assert.True(BinaryPrimitives.ReadUInt32LittleEndian(checkpoint.AsSpan(8)) == 11
            && BinaryPrimitives.ReadUInt64LittleEndian(checkpoint.AsSpan(12))
                == PersistenceHash.Compute(game, 0xc35bda298f01d8ae),
            "Both BIOS modes share checkpoint version 11 and the supported gpl951.bin fingerprint.");
        Assert.True(machine.Bus.Memory.AsSpan(0x8000, 4096).IndexOfAnyExcept((ushort)0) < 0,
            "Independent startup has no invented BIOS image or identity marker in memory.");
        var legacyBoot = new byte[MemoryBus.BootRomSize];
        Array.Fill(legacyBoot, byte.MaxValue);
        "GeneralPlus independent SPI/XIP boot v1"u8.CopyTo(legacyBoot);
        BinaryPrimitives.WriteUInt16LittleEndian(legacyBoot.AsSpan(8190), 0x8000);
        byte[] legacyCheckpoint = (byte[])checkpoint.Clone();
        BinaryPrimitives.WriteUInt64LittleEndian(legacyCheckpoint.AsSpan(12),
            PersistenceHash.Compute(game, PersistenceHash.Compute(legacyBoot)));
        Assert.True(!restored.TryRestoreCheckpoint(legacyCheckpoint, out _)
            && restored.CreateCheckpoint().AsSpan().SequenceEqual(checkpoint),
            "Older independent identities are rejected without changing the running state.");
        machine.RunFrame();
        restored.RunFrame();
        Assert.True(restored.CreateCheckpoint().AsSpan().SequenceEqual(machine.CreateCheckpoint())
            && restored.Audio.SequenceEqual(machine.Audio), "Independent restore continues deterministically.");
        var reference = new Gpl951xx(new byte[MemoryBus.BootRomSize], game);
        Assert.True(!reference.TryRestoreCheckpoint(checkpoint, out _), "An unrelated BIOS fingerprint still rejects an independent checkpoint.");
        Assert.True(!restored.TryRestoreCheckpoint(reference.CreateCheckpoint(), out _), "Independent mode rejects an unrelated BIOS fingerprint.");
        machine.Bus.Memory[0x50] = 0x1234;
        machine.Reset();
        Assert.True(machine.Cpu.ProgramCounter == 0x9040 && machine.Bus.Memory[0x50] == 0,
            "Cold boot reruns independent header loading after resetting RAM.");
        machine.Cpu.SetProgramCounter(0x8000);
        Assert.ThrowsAny<NotSupportedException>(machine.RunFrame);
    }

    [Fact]
    public void InvalidImagesAndConflictingBootOptionsAreRejected()
    {
        byte[] game = CreateGame();
        Assert.ThrowsAny<ArgumentException>(() => new Gpl951xx(new byte[MemoryBus.BootRomSize], game, bootMode: BootMode.Independent));
        Assert.ThrowsAny<InvalidDataException>(() => new Gpl951xx(bootMode: BootMode.Independent));

        byte[] invalid = (byte[])game.Clone();
        invalid[0] ^= 1;
        Assert.ThrowsAny<NotSupportedException>(() => new Gpl951xx(flashImage: invalid, bootMode: BootMode.Independent));
        invalid = (byte[])game.Clone();
        invalid[0x20] ^= 1;
        Assert.ThrowsAny<InvalidDataException>(() => new Gpl951xx(flashImage: invalid, bootMode: BootMode.Independent));
        foreach (uint entry in new uint[] { 0, 0x8000, 0x903f, 0x400000, uint.MaxValue })
        {
            invalid = (byte[])game.Clone();
            BinaryPrimitives.WriteUInt32LittleEndian(invalid.AsSpan(0x7c), entry);
            Assert.ThrowsAny<InvalidDataException>(() => new Gpl951xx(flashImage: invalid, bootMode: BootMode.Independent));
        }
    }

    [Fact]
    public void FileBackedSessionsRestoreWithoutCreatingABootImage()
    {
        byte[] game = CreateGame();
        ulong sourceHash = PersistenceHash.Compute(game);
        using var directory = new PersistenceTestDirectory();
        string gamePath = Path.Combine(directory.Path, "game.bin");
        string savePath = Path.Combine(directory.Path, "independent.sav");
        File.WriteAllBytes(gamePath, game);
        Assert.ThrowsAny<ArgumentNullException>(() => PersistentSession.Load(null!, gamePath));
        PersistentSession session = PersistentSession.LoadIndependent(gamePath, savePath);
        session.Machine.RunFrame();
        session.SaveSession(1000);
        PersistentSession reopened = PersistentSession.LoadIndependent(gamePath, savePath);
        Assert.True(reopened.RestoreSession() && reopened.Machine.Frames == 1 && reopened.OfflineSeconds(1025) == 25,
            "File-backed save, restore and time-away work without any boot ROM file.");
        Assert.ThrowsAny<ArgumentException>(() => PersistentSession.LoadIndependent(gamePath, gamePath));
        Assert.True(!File.Exists(Path.Combine(directory.Path, "gpl951.bin"))
            && PersistenceHash.Compute(File.ReadAllBytes(gamePath)) == sourceHash
            && PersistenceHash.Compute(game) == sourceHash, "Independent mode preserves sources and creates no vendor BIOS file.");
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
}
