// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;
using GeneralPlus.Core.Machine;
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
    public async Task AGameRunsPausesAndResumesAfterShutdown()
    {
        byte[] rom = Rom();
        var output = new TestOutput();
        var host = new TestHost(output, _directory);
        HostStart start = await host.StartAsync(output, compiledCode: true);
        Assert.False(start.CompiledCodeAvailable);
        Assert.Equal("Started.", await host.OpenGameAsync("game.bin", rom, "auto"));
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
        Assert.StartsWith("Resumed", await host.OpenGameAsync("game.bin", rom, "auto"), StringComparison.Ordinal);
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
        await Assert.ThrowsAsync<EmulatorHostException>(() => host.OpenGameAsync("game.bin", new byte[1000], "auto"));
        await Assert.ThrowsAsync<EmulatorHostException>(host.ColdBootAsync);
        Assert.Equal("Started.", await host.OpenGameAsync("game.bin", Rom(), "auto"));
        host.Shutdown();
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
        await host.OpenGameAsync("game.bin", rom, "auto");
        // A directory in the save file's place makes writing it fail.
        string save = Path.Combine(_directory, "saves", "game.sav");
        Directory.CreateDirectory(save);

        Assert.False(host.TrySave());
        await Assert.ThrowsAsync<EmulatorHostException>(host.ExportSaveAsync);
        Assert.Null(await host.OpenGameAsync("other.bin", other, "auto"));
        int pictures = output.Pictures;
        await Until(() => output.Pictures > pictures + 3);
        Directory.Delete(save);
        Assert.True(host.TrySave());
        Assert.True(File.Exists(save));

        File.Delete(save);
        Directory.CreateDirectory(save);
        Assert.Equal("Started.", await host.OpenGameAsync("other.bin", other, "auto", discardUnsaved: true));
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
        await host.OpenGameAsync("game.bin", Rom(), "auto");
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

    private static async Task Until(Func<bool> condition)
    {
        for (int attempt = 0; attempt < 500 && !condition(); attempt++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
        Assert.True(condition());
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
