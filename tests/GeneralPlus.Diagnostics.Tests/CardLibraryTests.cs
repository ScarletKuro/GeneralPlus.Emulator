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
        }, Keys(files));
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
        }, Keys(files));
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
        }, Keys(files));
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
        }, Keys(files));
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
        }, Keys(files));
        var machine = TestMachine.Create("tamagotchi-smart");
        await library.ExecuteAsync(machine, Slot, new(CardOperation.Import, "card.bin", Image: Image(1)));
        byte[] checkpoint = machine.CreateCheckpoint();
        var elsewhere = TestMachine.Create("tamagotchi-smart");
        var empty = new CardLibrary(_ => Task.FromResult<byte[]?>(null), (_, _) => Task.CompletedTask,
            _ => Task.FromResult<IReadOnlyList<string>>([]));

        Assert.True(elsewhere.TryRestoreCheckpoint(checkpoint, out string? error), error);
        string? message = await empty.ReconnectAsync(elsewhere);
        Assert.NotNull(message);
        Assert.Contains("card.bin", message);
        Assert.Null(elsewhere.RemovableFlash);
        Assert.Equal("", elsewhere.PendingRemovableFlashHash);
    }

    [Fact]
    public async Task EjectKeepsAWriteTheFirmwareMadeWhileTheCardWasBeingStored()
    {
        var files = new Dictionary<string, byte[]>();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool delay = false;
        var library = new CardLibrary(key => Task.FromResult(files.GetValueOrDefault(key)), async (key, bytes) =>
        {
            if (delay && key.StartsWith("card:", StringComparison.Ordinal))
            {
                delay = false;
                entered.TrySetResult();
                await release.Task;
            }
            files[key] = bytes.ToArray();
        }, Keys(files));
        var machine = TestMachine.Create("tamagotchi-smart");
        CardSlotState imported = await library.ExecuteAsync(machine, Slot, new(CardOperation.Import, "card.bin", Image: Image(1)));
        Assert.NotNull(imported.InsertedHash);
        Program(machine, 8, 0xf0);
        delay = true;

        Task<CardSlotState> eject = library.ExecuteAsync(machine, Slot, new(CardOperation.Eject));
        await entered.Task;
        // The firmware keeps running while the browser stores the card.
        Program(machine, 9, 0xa5);
        release.SetResult();
        await eject;

        Assert.Null(machine.RemovableFlash);
        Assert.Equal(0xa5, files["card:" + imported.InsertedHash][9]);
    }

    [Fact]
    public async Task LibrariesSharingStorageKeepEachOthersCards()
    {
        var shared = new Dictionary<string, byte[]>();
        CardLibrary Library() => new(key => Task.FromResult(shared.GetValueOrDefault(key)), (key, bytes) =>
        {
            shared[key] = bytes.ToArray();
            return Task.CompletedTask;
        }, Keys(shared));
        CardLibrary first = Library();
        CardLibrary second = Library();
        var one = TestMachine.Create("tamagotchi-smart");
        var two = TestMachine.Create("tamagotchi-smart");

        await first.ExecuteAsync(one, Slot, new(CardOperation.Import, "one.bin", Image: Image(1)));
        await second.ExecuteAsync(two, Slot, new(CardOperation.Import, "two.bin", Image: Image(2)));
        CardSlotState state = await first.ExecuteAsync(one, Slot, new(CardOperation.Import, "three.bin", Image: Image(3)));

        Assert.Equal(["one.bin", "three.bin", "two.bin"], state.Cards.Select(card => card.Name));
    }

    [Fact]
    public async Task ACapturedCardMatchesTheCheckpointTakenWithIt()
    {
        var files = new Dictionary<string, byte[]>();
        var library = new CardLibrary(key => Task.FromResult(files.GetValueOrDefault(key)), (key, bytes) =>
        {
            files[key] = bytes.ToArray();
            return Task.CompletedTask;
        }, Keys(files));
        var machine = TestMachine.Create("tamagotchi-smart");
        await library.ExecuteAsync(machine, Slot, new(CardOperation.Import, "card.bin", Image: Image(1)));
        Program(machine, 8, 0x12);

        CardSnapshot? card = library.Capture(machine);
        byte[] checkpoint = machine.CreateCheckpoint();
        // Frames run while the browser stores: a later write belongs to the next save.
        Program(machine, 9, 0xa5);
        Assert.NotNull(card);
        await library.StoreAsync(card);
        var resumed = TestMachine.Create("tamagotchi-smart");
        Assert.True(resumed.TryRestoreCheckpoint(checkpoint, out string? error), error);
        Assert.Null(await library.ReconnectAsync(resumed));

        Assert.NotNull(resumed.RemovableFlash);
        Assert.Equal(0x12, resumed.RemovableFlash.Data.Span[8]);
        Assert.Equal(0xff, resumed.RemovableFlash.Data.Span[9]);
        Assert.NotNull(library.Capture(machine));
    }

    [Fact]
    public async Task AnOlderSnapshotDoesNotOverwriteANewerOne()
    {
        var files = new Dictionary<string, byte[]>();
        var library = new CardLibrary(key => Task.FromResult(files.GetValueOrDefault(key)), (key, bytes) =>
        {
            files[key] = bytes.ToArray();
            return Task.CompletedTask;
        }, Keys(files));
        var machine = TestMachine.Create("tamagotchi-smart");
        CardSlotState imported = await library.ExecuteAsync(machine, Slot, new(CardOperation.Import, "card.bin", Image: Image(1)));
        Program(machine, 8, 0x12);
        CardSnapshot? older = library.Capture(machine);
        Program(machine, 9, 0xa5);
        await library.SaveAsync(machine);

        Assert.NotNull(older);
        await library.StoreAsync(older);
        Assert.Equal(0xa5, files["card:" + imported.InsertedHash][9]);
    }

    [Fact]
    public async Task OverlappingImportsFromTwoLibrariesKeepBothCards()
    {
        var shared = new Dictionary<string, byte[]>();
        var firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool hold = true;
        var first = new CardLibrary(key => Task.FromResult(shared.GetValueOrDefault(key)), async (key, bytes) =>
        {
            if (hold)
            {
                hold = false;
                firstStarted.SetResult();
                await resume.Task;
            }
            shared[key] = bytes.ToArray();
        }, Keys(shared));
        var second = new CardLibrary(key => Task.FromResult(shared.GetValueOrDefault(key)), (key, bytes) =>
        {
            shared[key] = bytes.ToArray();
            return Task.CompletedTask;
        }, Keys(shared));

        Task<CardSlotState> left = first.ExecuteAsync(TestMachine.Create("tamagotchi-smart"), Slot,
            new(CardOperation.Import, "left.bin", Image: Image(1)));
        await firstStarted.Task;
        await second.ExecuteAsync(TestMachine.Create("tamagotchi-smart"), Slot, new(CardOperation.Import, "right.bin", Image: Image(2)));
        resume.SetResult();
        CardSlotState state = await left;

        Assert.Equal(["left.bin", "right.bin"], state.Cards.Select(card => card.Name));
    }

    [Fact]
    public async Task ASaveQueuedBehindAnEjectCompletes()
    {
        var files = new Dictionary<string, byte[]>();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool delay = false;
        var library = new CardLibrary(key => Task.FromResult(files.GetValueOrDefault(key)), async (key, bytes) =>
        {
            if (delay && key.StartsWith("card:", StringComparison.Ordinal))
            {
                delay = false;
                entered.TrySetResult();
                await release.Task;
            }
            files[key] = bytes.ToArray();
        }, Keys(files));
        var machine = TestMachine.Create("tamagotchi-smart");
        await library.ExecuteAsync(machine, Slot, new(CardOperation.Import, "card.bin", Image: Image(1)));
        Program(machine, 8, 0x12);
        delay = true;

        Task<CardSlotState> eject = library.ExecuteAsync(machine, Slot, new(CardOperation.Eject));
        await entered.Task;
        Task save = library.SaveAsync(machine);
        // The firmware writes after the save queued; the eject must keep it.
        Program(machine, 9, 0xa5);
        release.SetResult();
        await eject;
        await save;

        Assert.Null(machine.RemovableFlash);
        byte[] stored = files.Single(pair => pair.Key.StartsWith("card:", StringComparison.Ordinal)).Value;
        Assert.Equal(0x12, stored[8]);
        Assert.Equal(0xa5, stored[9]);
    }

    private static Func<string, Task<IReadOnlyList<string>>> Keys(Dictionary<string, byte[]> files)
    {
        return prefix => Task.FromResult<IReadOnlyList<string>>(
            files.Keys.Where(key => key.StartsWith(prefix, StringComparison.Ordinal)).ToArray());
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
