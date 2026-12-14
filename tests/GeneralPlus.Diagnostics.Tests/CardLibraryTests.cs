// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.Security.Cryptography;
using GeneralPlus.Core.Hardware;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using Xunit;

namespace GeneralPlus.Diagnostics.Tests;

public sealed class CardLibraryTests
{
    [Fact]
    public async Task LanguageVariantsWithTheSameIdRemainSeparateAndWritesSurviveReimport()
    {
        var files = new Dictionary<string, byte[]>();
        CardLibrary Library() => new(key => Task.FromResult(files.GetValueOrDefault(key)), (key, bytes) =>
        {
            files[key] = bytes.ToArray();
            return Task.CompletedTask;
        });
        CardLibrary library = Library();
        var machine = TestMachine.Create("tamagotchi-smart");
        byte[] first = Image(1);
        CardSlotState state = await library.ExecuteAsync(machine, Slot, new(CardOperation.Import, "original.bin", Image: first));
        Assert.NotNull(state.InsertedHash);
        string firstHash = state.InsertedHash;
        Program(machine, 8, 0x12);
        state = await library.ExecuteAsync(machine, Slot, new(CardOperation.Import, "translated.bin", Image: Image(2)));
        Assert.Equal(2, state.Cards.Length);
        Assert.Equal(state.Cards[0].CardId, state.Cards[1].CardId);
        Assert.NotEqual(firstHash, state.InsertedHash);
        library = Library();
        await library.ExecuteAsync(machine, Slot, new(CardOperation.Eject));
        state = await library.ExecuteAsync(machine, Slot, new(CardOperation.Import, "original.bin", Image: first));
        Assert.Equal(firstHash, state.InsertedHash);
        Assert.NotNull(machine.RemovableFlash);
        Assert.Equal(0x12, machine.RemovableFlash.Data.Span[8]);
        Assert.Equal(255, first[8]);
        await library.ExecuteAsync(machine, Slot, new(CardOperation.Eject));
        Assert.Null(machine.RemovableFlash);
        await library.ExecuteAsync(machine, Slot, new(CardOperation.Insert, Hash: firstHash));
        Assert.NotNull(machine.RemovableFlash);
        Assert.Equal(0x12, machine.RemovableFlash.Data.Span[8]);
    }

    [Fact]
    public void ValidationRejectsBadHeaderPayloadAndPackageBounds()
    {
        byte[] image = Image(1);
        CardImage.Validate(image, Slot);
        image[50] ^= 1;
        Assert.Throws<InvalidDataException>(() => CardImage.Validate(image, Slot));
        image = Image(1);
        image[5000] ^= 1;
        Assert.Throws<InvalidDataException>(() => CardImage.Validate(image, Slot));
        image = Image(1);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(4104), uint.MaxValue);
        Checksums(image);
        Assert.Throws<InvalidDataException>(() => CardImage.Validate(image, Slot));
    }

    [Fact]
    public async Task FailedImportPreservesInsertedCard()
    {
        var files = new Dictionary<string, byte[]>();
        var library = new CardLibrary(key => Task.FromResult(files.GetValueOrDefault(key)), (key, bytes) =>
        {
            files[key] = bytes;
            return Task.CompletedTask;
        });
        var machine = TestMachine.Create("tamagotchi-smart");
        await library.ExecuteAsync(machine, Slot, new(CardOperation.Import, "valid.bin", Image: Image(1)));
        string hash = machine.RemovableFlashHash;
        await Assert.ThrowsAsync<InvalidDataException>(() => library.ExecuteAsync(machine, Slot, new(CardOperation.Import, "bad.bin", Image: new byte[100])));
        Assert.Equal(hash, machine.RemovableFlashHash);
    }

    [Fact]
    public async Task AnUnchangedCardIsNotStoredAgain()
    {
        var files = new Dictionary<string, byte[]>();
        int cardWrites = 0;
        var library = new CardLibrary(key => Task.FromResult(files.GetValueOrDefault(key)), (key, bytes) =>
        {
            cardWrites += key.StartsWith("card:", StringComparison.Ordinal) ? 1 : 0;
            files[key] = bytes;
            return Task.CompletedTask;
        });
        var machine = TestMachine.Create("tamagotchi-smart");
        await library.ExecuteAsync(machine, Slot, new(CardOperation.Import, "card.bin", Image: Image(1)));
        int afterImport = cardWrites;

        await library.SaveAsync(machine);
        await library.SaveAsync(machine);
        Assert.Equal(afterImport, cardWrites);
        Program(machine, 8, 0x12);
        await library.SaveAsync(machine);
        await library.SaveAsync(machine);
        Assert.Equal(afterImport + 1, cardWrites);
    }

    [Fact]
    public async Task ARestoredSessionTakesTheCardFromTheLibraryNotItsCheckpoint()
    {
        var files = new Dictionary<string, byte[]>();
        var library = new CardLibrary(key => Task.FromResult(files.GetValueOrDefault(key)), (key, bytes) =>
        {
            files[key] = bytes;
            return Task.CompletedTask;
        });
        var machine = TestMachine.Create("tamagotchi-smart");
        await library.ExecuteAsync(machine, Slot, new(CardOperation.Import, "card.bin", Image: Image(1)));
        byte[] older = machine.CreateCheckpoint();
        // Another session writes to the card after this checkpoint.
        Program(machine, 8, 0x12);
        await library.SaveAsync(machine);
        var resumed = TestMachine.Create("tamagotchi-smart");

        Assert.True(resumed.TryRestoreCheckpoint(older, out string? error), error);
        Assert.Null(resumed.RemovableFlash);
        Assert.Equal(machine.RemovableFlashHash, resumed.PendingRemovableFlashHash);
        Assert.Null(await library.ReconnectAsync(resumed));
        Assert.NotNull(resumed.RemovableFlash);
        Assert.Equal(0x12, resumed.RemovableFlash.Data.Span[8]);
        await library.SaveAsync(resumed);
        Assert.Equal(0x12, files["card:" + machine.RemovableFlashHash][8]);
    }

    [Fact]
    public async Task ACardMissingFromTheLibraryIsEjectedWithAMessage()
    {
        var files = new Dictionary<string, byte[]>();
        var library = new CardLibrary(key => Task.FromResult(files.GetValueOrDefault(key)), (key, bytes) =>
        {
            files[key] = bytes;
            return Task.CompletedTask;
        });
        var machine = TestMachine.Create("tamagotchi-smart");
        await library.ExecuteAsync(machine, Slot, new(CardOperation.Import, "card.bin", Image: Image(1)));
        byte[] checkpoint = machine.CreateCheckpoint();
        var elsewhere = TestMachine.Create("tamagotchi-smart");
        var empty = new CardLibrary(_ => Task.FromResult<byte[]?>(null), (_, _) => Task.CompletedTask);

        Assert.True(elsewhere.TryRestoreCheckpoint(checkpoint, out string? error), error);
        string? message = await empty.ReconnectAsync(elsewhere);
        Assert.NotNull(message);
        Assert.Contains("card.bin", message);
        Assert.Null(elsewhere.RemovableFlash);
        Assert.Equal("", elsewhere.PendingRemovableFlashHash);
    }

    private static CardSlotProfile Slot
    {
        get
        {
            CardSlotProfile? slot = TestMachine.Controls("tamagotchi-smart").Definition.CardSlot;
            Assert.NotNull(slot);
            return slot;
        }
    }

    private static void Program(Gpl951xx machine, int address, byte value)
    {
        Assert.NotNull(machine.RemovableFlash);
        machine.RemovableFlash.Begin(6);
        machine.RemovableFlash.Begin(2);
        machine.RemovableFlash.Transfer(0);
        machine.RemovableFlash.Transfer((byte)(address >> 8));
        machine.RemovableFlash.Transfer((byte)address);
        machine.RemovableFlash.Transfer(value);
    }

    private static byte[] Image(byte variant)
    {
        var image = new byte[0x20000];
        BinaryPrimitives.WriteUInt16LittleEndian(image, 31);
        image.AsSpan(4, 12).Fill(255);
        "BANDAINTPD_0_0_0"u8.CopyTo(image.AsSpan(16));
        "TAMASUMA_TIM0000"u8.CopyTo(image.AsSpan(32));
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(50), 3);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(4096), 0x3232);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(4098), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(4104), 20);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(4108), 1);
        image[4116] = variant;
        Checksums(image);
        return image;
    }

    private static void Checksums(byte[] image)
    {
        ushort checksum = 0;
        for (int i = 4096; i < image.Length; i += 2)
        {
            checksum = unchecked((ushort)(checksum + BinaryPrimitives.ReadUInt16LittleEndian(image.AsSpan(i))));
        }
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2), checksum);
        MD5.HashData(image.AsSpan(0, 64)).CopyTo(image.AsSpan(64));
    }
}
