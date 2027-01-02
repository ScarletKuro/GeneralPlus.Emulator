// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices.Profiles;
using Xunit;

namespace GeneralPlus.Hosting.Tests;

public sealed class LocalEmulatorHostTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "host-test-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task AnImportedProfileIsKeptUntilItIsRemoved()
    {
        string json = Board("Mine", 0);
        var output = new TestOutput();
        var host = new TestHost(output, _directory);
        await host.StartAsync(output, compiledCode: false);
        ProfileImport import = await host.ImportProfileAsync(json, null);
        await Assert.ThrowsAsync<EmulatorHostException>(() => host.ImportProfileAsync("{}", null));
        host.Shutdown();
        string file = Path.Combine(_directory, "imported-profiles", "gpl951xx", "mine.json");
        Assert.Equal(json, File.ReadAllText(file));

        host = new TestHost(output, _directory);
        HostStart start = await host.StartAsync(output, compiledCode: false);
        Assert.Null(start.ProfileProblem);
        Assert.Equal(json, start.Profiles.TextOf(import.Imported.Id));
        await host.ExportProfileAsync("mine.json", json);
        Assert.NotNull(host.Exported);
        Assert.Equal(json, System.Text.Encoding.UTF8.GetString(host.Exported.Value.Container));
        Assert.DoesNotContain((await host.RemoveProfileAsync(import.Imported.Id)).Profiles, profile => profile.Imported);
        Assert.False(File.Exists(file));
        host.Shutdown();

        File.WriteAllText(file, "{}");
        host = new TestHost(output, _directory);
        start = await host.StartAsync(output, compiledCode: false);
        Assert.Single(start.Profiles.Profiles);
        Assert.Contains("gpl951xx/mine", start.ProfileProblem, StringComparison.Ordinal);
        host.Shutdown();
    }

    [Fact]
    public async Task ARunningGameKeepsItsBoardWhileItsImportedProfileChanges()
    {
        var output = new TestOutput();
        var host = new TestHost(output, _directory);
        await host.StartAsync(output, compiledCode: false);
        string id = (await host.ImportProfileAsync(Board("First", 0), null)).Imported.Id;
        await OpenAsync(host, "game.bin", Rom(), id);

        await host.ImportProfileAsync(Board("Second", 1), null);
        await host.ExportSaveAsync();
        Assert.NotNull(host.Exported);
        Assert.Equal("First.sav", host.Exported.Value.Name);
        await host.ImportSaveAsync(host.Exported.Value.Container);
        await host.ExportSaveAsync();
        Assert.Equal("First.sav", host.Exported.Value.Name);

        Assert.StartsWith("Device restarted with Second.", await host.SelectProfileAsync(id), StringComparison.Ordinal);
        host.Shutdown();
    }

    [Fact]
    public async Task ImportsMadeAtOnceAreAllKept()
    {
        var output = new TestOutput();
        var host = new TestHost(output, _directory);
        await host.StartAsync(output, compiledCode: false);

        ProfileImport[] imports = await Task.WhenAll(Enumerable.Range(0, 16)
            .Select(number => host.ImportProfileAsync(Board("Mine", 0, $"mine-{number}"), null)));

        Assert.Equal(16, imports.Max(import => import.Profiles.Profiles.Count(profile => profile.Imported)));
        host.Shutdown();
    }

    // A file in another encoding can be within the limit and its stored form beyond it.
    [Fact]
    public async Task AProfileTooLargeToReadBackIsRefused()
    {
        var output = new TestOutput();
        var host = new TestHost(output, _directory);
        await host.StartAsync(output, compiledCode: false);
        await host.ImportProfileAsync(Board("Mine", 0), null);

        string large = Board(new string('あ', 100_000), 0);
        EmulatorHostException refused = await Assert.ThrowsAsync<EmulatorHostException>(() => host.ImportProfileAsync(large, null));
        Assert.Equal(ConfigurationJson.TooLong, refused.Message);
        host.Shutdown();

        host = new TestHost(output, _directory);
        HostStart start = await host.StartAsync(output, compiledCode: false);
        Assert.Null(start.ProfileProblem);
        Assert.Contains(start.Profiles.Profiles, profile => profile.Name == "Mine");
        host.Shutdown();
    }

    private static string Board(string name, int bit, string id = "mine") => $$$"""
        {"id":"{{{id}}}","name":"{{{name}}}","buttons":{"A":[{"port":"B","bit":{{{bit}}},"activeLow":true}]}}
        """;

    [Fact]
    public async Task AGameRunsPausesAndResumesAfterShutdown()
    {
        byte[] rom = Rom();
        var output = new TestOutput();
        var host = new TestHost(output, _directory);
        HostStart start = await host.StartAsync(output, compiledCode: true);
        Assert.False(start.CompiledCodeAvailable);
        Assert.Equal("Started.", await OpenAsync(host, "game.bin", rom, "board"));
        await Until(() => output.Pictures > 5 && output.Playing);
        Assert.Equal("128x128", output.Size);
        // One channel, so that no output can play a board's only channel in one ear.
        Assert.Equal(PcmFormat.SampleRate / 30, output.Samples);

        host.SetPaused(true);
        await Until(() => !output.Playing);
        int pictures = output.Pictures;
        await Task.Delay(150, TestContext.Current.CancellationToken);
        Assert.Equal(pictures, output.Pictures);

        host.Shutdown();
        Assert.True(output.Disposed);
        Assert.Null(output.Stopped);
        Assert.Single(Directory.GetFiles(Path.Combine(_directory, "saves"), "*.sav"));

        output = new TestOutput();
        host = new TestHost(output, _directory);
        await host.StartAsync(output, compiledCode: false);
        Assert.StartsWith("Resumed", await OpenAsync(host, "game.bin", rom, "board"), StringComparison.Ordinal);
        await host.ExportSaveAsync();
        Assert.NotNull(host.Exported);
        Assert.StartsWith("Imported the save. Resumed", await host.ImportSaveAsync(host.Exported.Value.Container),
            StringComparison.Ordinal);
        Assert.EndsWith(".sav", host.Exported.Value.Name, StringComparison.Ordinal);
        host.Shutdown();
    }

    [Fact]
    public async Task AFileThatIsNoGameIsReportedAndTheHostKeepsRunning()
    {
        var output = new TestOutput();
        var host = new TestHost(output, _directory);
        await host.StartAsync(output, compiledCode: false);
        await Assert.ThrowsAsync<EmulatorHostException>(() => OpenAsync(host, "game.bin", new byte[1000], "board"));
        // Nothing starts before the player has chosen the device of an unknown ROM.
        await Assert.ThrowsAsync<EmulatorHostException>(() => OpenAsync(host, "game.bin", Rom(), "auto"));
        await Assert.ThrowsAsync<EmulatorHostException>(host.ColdBootAsync);
        Assert.Equal("Started.", await OpenAsync(host, "game.bin", Rom(), "board"));
        host.Shutdown();
    }

    [Fact]
    public async Task AnImportKeepsTheSaveItReplacesAndRestoringSwapsThem()
    {
        var output = new TestOutput();
        var host = new TestHost(output, _directory);
        await host.StartAsync(output, compiledCode: false);
        await OpenAsync(host, "game.bin", Rom(), "board");
        await host.ExportSaveAsync();
        Assert.NotNull(host.Exported);
        Assert.False(await host.HasPreviousSaveAsync());
        await Assert.ThrowsAsync<EmulatorHostException>(host.RestorePreviousSaveAsync);

        // A save that is refused leaves the game and its save alone.
        string save = Path.Combine(_directory, "saves", "game.sav");
        byte[] stored = File.ReadAllBytes(save);
        await Assert.ThrowsAsync<EmulatorHostException>(() => host.ImportSaveAsync(new byte[100]));
        Assert.Equal(stored, File.ReadAllBytes(save));
        Assert.False(await host.HasPreviousSaveAsync());

        await host.ImportSaveAsync(SaveMarker.Create(Rom(), 0x2222));
        Assert.True(await host.HasPreviousSaveAsync());
        Assert.Equal(0x2222, SaveMarker.Read(Rom(), File.ReadAllBytes(save)));
        Assert.Equal(0, SaveMarker.Read(Rom(), File.ReadAllBytes(save + ".bak")));

        Assert.StartsWith("Restored the previous save. Resumed", await host.RestorePreviousSaveAsync(), StringComparison.Ordinal);
        Assert.Equal(0, SaveMarker.Read(Rom(), File.ReadAllBytes(save)));
        Assert.Equal(0x2222, SaveMarker.Read(Rom(), File.ReadAllBytes(save + ".bak")));
        host.Shutdown();
        Assert.Single(Directory.GetFiles(Path.Combine(_directory, "saves"), "*.sav"));
    }

    [Fact]
    public async Task AnImportThatCannotResumeSaysSo()
    {
        byte[] rom = Rom();
        // The game's own storage, without a running session.
        SpiSession session = SpiSession.LoadIndependent(new RomImage(rom), null);
        byte[] progress = SpiSession.CreateSave(rom, session.Machine.Bus.Flash.Data.Span,
            session.Machine.Rtc.ExportPersistentState(), [], 0);
        var output = new TestOutput();
        var host = new TestHost(output, _directory);
        await host.StartAsync(output, compiledCode: false);
        await OpenAsync(host, "game.bin", rom, "board");

        string status = await host.ImportSaveAsync(progress);

        Assert.Contains("only the game's own progress", status, StringComparison.Ordinal);
        Assert.True(await host.HasPreviousSaveAsync());
        host.Shutdown();
    }

    [Fact]
    public async Task AutomaticSavesAreWrittenWhileTheGameRunsAndNeverReplaceANewerOne()
    {
        var output = new TestOutput();
        var host = new TestHost(output, _directory) { SaveInterval = 2 };
        await host.StartAsync(output, compiledCode: false);
        await OpenAsync(host, "game.bin", Rom(), "board");
        string save = Path.Combine(_directory, "saves", "game.sav");
        await Until(() => File.Exists(save));
        for (int round = 0; round < 10; round++)
        {
            int pictures = output.Pictures;
            await Until(() => output.Pictures > pictures + 3);
            host.SetPaused(true);
            await host.ExportSaveAsync();
            Assert.NotNull(host.Exported);
            await Task.Delay(30, TestContext.Current.CancellationToken);
            Assert.Equal(host.Exported.Value.Container, File.ReadAllBytes(save));
            host.SetPaused(false);
        }
        host.Shutdown();
        Assert.Empty(Directory.GetFiles(Path.Combine(_directory, "saves"), "*.tmp"));
    }

    [Fact]
    public async Task AGameThatCannotBeSavedStaysOpenUntilItsProgressIsGivenUp()
    {
        byte[] rom = Rom();
        byte[] other = Rom();
        other[^1] = 0;
        var output = new TestOutput();
        var host = new TestHost(output, _directory);
        await host.StartAsync(output, compiledCode: false);
        Assert.True(host.TrySave());
        await OpenAsync(host, "game.bin", rom, "board");
        await host.ImportSaveAsync(SaveMarker.Create(rom, 0x1234));
        // A directory in the save file's place makes writing it fail.
        string save = Path.Combine(_directory, "saves", "game.sav");
        File.Delete(save);
        Directory.CreateDirectory(save);

        Assert.False(host.TrySave());
        // The file is then the only way to keep the progress.
        await host.ExportSaveAsync();
        Assert.NotNull(host.Exported);
        Assert.Equal(0x1234, SaveMarker.Read(rom, host.Exported.Value.Container));
        Assert.Empty(Directory.GetFileSystemEntries(save));
        await Until(() => output.Status?.StartsWith("Saving failed, so only an exported file", StringComparison.Ordinal) == true);
        Assert.Null(await OpenAsync(host, "other.bin", other, "board"));
        int pictures = output.Pictures;
        await Until(() => output.Pictures > pictures + 3);
        Directory.Delete(save);
        Assert.True(host.TrySave());
        Assert.Equal(0x1234, SaveMarker.Read(rom, File.ReadAllBytes(save)));

        File.Delete(save);
        Directory.CreateDirectory(save);
        Assert.Equal("Started.", await OpenAsync(host, "other.bin", other, "board", discardUnsaved: true));
        Assert.True(host.TrySave());
        host.Shutdown();
        Assert.True(output.Disposed);
    }

    [Fact]
    public async Task CommandsBetweenFramesDoNotSpeedUpTheGame()
    {
        var output = new TestOutput();
        var host = new TestHost(output, _directory);
        await host.StartAsync(output, compiledCode: false);
        await OpenAsync(host, "game.bin", Rom(), "board");
        await Until(() => output.Pictures > 5);

        // A turned dial sends a command for every movement of the pointer.
        int pictures = output.Pictures;
        long started = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(1))
        {
            host.TurnHandle(1);
            await Task.Delay(1, TestContext.Current.CancellationToken);
        }
        double due = Stopwatch.GetElapsedTime(started).TotalSeconds * 30;
        Assert.InRange(output.Pictures - pictures, 1, due + 4);
        host.Shutdown();
    }

    /// <summary>Silence chosen while nothing plays holds from the first sample on, without a fade from the old volume.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AVolumeChosenWhilePausedOrMutedHoldsFromTheFirstSample(bool pause)
    {
        var output = new TestOutput();
        var host = new TestHost(output, _directory);
        await host.StartAsync(output, compiledCode: false);
        await OpenAsync(host, "game.bin", LoudRom(), "board");
        await Until(() => output.Loudest > 0x1000);

        async Task Frames(int count)
        {
            int pictures = output.Pictures;
            await Until(() => output.Pictures >= pictures + count);
        }

        if (pause)
        {
            host.SetPaused(true);
            await Until(() => !output.Playing);
        }
        else
        {
            host.SetMuted(true);
            await Frames(3);
        }
        int discards = output.Discards;
        host.SetVolume(0);
        output.Loudest = 0;
        host.SetPaused(false);
        host.SetMuted(false);
        await Frames(3);

        Assert.Equal(0, output.Loudest);
        // Sound queued before the pause was still to play at the old volume.
        Assert.Equal(pause ? discards + 1 : discards, output.Discards);
        host.SetVolume(1);
        await Until(() => output.Loudest > 0x1000);
        host.Shutdown();
        Assert.Null(output.Stopped);
    }

    [Fact]
    public async Task AVolumeChosenWhileMutedHoldsEvenWhenNoFramePlayedMuted()
    {
        var output = new TestOutput();
        var host = new TestHost(output, _directory);
        await host.StartAsync(output, compiledCode: false);
        await OpenAsync(host, "game.bin", LoudRom(), "board");
        await Until(() => output.Loudest > 0x1000);

        int pictures = int.MaxValue;
        output.BetweenFrames = () =>
        {
            host.SetMuted(true);
            host.SetVolume(0);
            host.SetMuted(false);
            output.Loudest = 0;
            pictures = output.Pictures;
        };
        await Until(() => output.BetweenFrames is null && output.Pictures - 3 >= pictures);

        Assert.Equal(0, output.Loudest);
        host.Shutdown();
        Assert.Null(output.Stopped);
    }

    private static async Task<string?> OpenAsync(IEmulatorHost host, string name, byte[] rom, string profile, bool discardUnsaved = false)
    {
        return await host.OpenGameAsync(name, await host.PrepareRomAsync(rom), profile, discardUnsaved);
    }

    private static async Task Until(Func<bool> condition)
    {
        for (int attempt = 0; attempt < 500 && !condition(); attempt++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
        Assert.True(condition());
    }

    // A program that puts a steady level on the first DAC and then loops in place.
    private static byte[] LoudRom()
    {
        byte[] rom = Rom();
        // r1 = value; [register] = r1, for the DAC's control and data and the timer that plays it
        ushort[] program =
        [
            0x9309, 0x2800, 0xd311, 0x78f0,
            0x9309, 0x4000, 0xd311, 0x78f1,
            0xd311, 0x78f1,
            0x9309, 0xf448, 0xd311, 0x78e2,
            0x9309, 0x2060, 0xd311, 0x78e0,
            0xee41
        ];
        for (int index = 0; index < program.Length; index++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(rom.AsSpan(0x80 + (index * 2)), program[index]);
        }
        return rom;
    }

    // A program that loops in place.
    private static byte[] Rom()
    {
        var rom = new byte[0x100000];
        Array.Fill(rom, byte.MaxValue);
        "GP-SPIF-HEADER--0123456789abcdef"u8.CopyTo(rom);
        BinaryPrimitives.WriteUInt32LittleEndian(rom.AsSpan(0x7c), 0x9040);
        BinaryPrimitives.WriteUInt16LittleEndian(rom.AsSpan(0x80), 0xee41);
        return rom;
    }
}
