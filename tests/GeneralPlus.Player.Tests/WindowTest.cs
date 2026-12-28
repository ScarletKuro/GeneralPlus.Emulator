// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Xunit;

namespace GeneralPlus.Player.Tests;

/// <summary>A test of the real window and emulator, with files of its own.</summary>
[Collection("Window")]
public abstract class WindowTest : IDisposable
{
    // Lives as long as the process: ending it from a test would wait for its own thread.
    private static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(HeadlessApplication));

    protected string DataDirectory { get; } = Path.Combine(Path.GetTempPath(), "player-test-" + Guid.NewGuid().ToString("N"));

    private protected TestAudio Audio { get; } = new();

    public void Dispose()
    {
        if (Directory.Exists(DataDirectory))
        {
            Directory.Delete(DataDirectory, recursive: true);
        }
    }

    private protected async Task<MainWindow> OpenWindowAsync(string? profiles = null, IControllerSource? controllers = null)
    {
        var window = new MainWindow(new PlayerArguments(DataDirectory) { ProfileDirectory = profiles }, () => Audio, () => controllers);
        window.Show();
        await Until(() => window.Player.Ready);
        return window;
    }

    protected static async Task Until(Func<bool> condition)
    {
        for (int attempt = 0; attempt < 500 && !condition(); attempt++)
        {
            await Task.Delay(10);
        }
        Assert.True(condition());
    }

    protected static async Task OnInterfaceThread(Func<Task> test)
    {
        await Session.Dispatch(async () =>
        {
            await test();
            Dispatcher.UIThread.RunJobs();
            return true;
        }, TestContext.Current.CancellationToken);
    }

    protected static Point Center(Visual visual, Visual window) => Place(visual, window).Center;

    protected static Rect Place(Visual visual, Visual window)
    {
        Matrix? transform = visual.TransformToVisual(window);
        Assert.NotNull(transform);
        return new Rect(visual.Bounds.Size).TransformToAABB(transform.Value);
    }

    protected static async Task CaptureAsync(Window window, string name)
    {
        await Task.Delay(300);
        using WriteableBitmap? picture = window.CaptureRenderedFrame();
        Assert.NotNull(picture);
        if (Environment.GetEnvironmentVariable("GENERALPLUS_SCREENSHOTS") is { } directory)
        {
            Directory.CreateDirectory(Path.Combine(directory, "panels"));
            picture.Save(Path.Combine(directory, "panels", name + ".png"), new PngBitmapEncoderOptions());
        }
    }

    /// <summary>A ROM for the external bus of a GPL162xx: its reset vector leads to an endless loop.</summary>
    protected static byte[] ParallelRom()
    {
        var rom = new byte[0x20000];
        Array.Fill(rom, byte.MaxValue);
        BinaryPrimitives.WriteUInt16LittleEndian(rom.AsSpan(2 * 0x9000), 0xee41);
        BinaryPrimitives.WriteUInt16LittleEndian(rom.AsSpan(2 * 0xfff7), 0x9000);
        return rom;
    }

    protected static byte[] Rom()
    {
        var rom = new byte[0x100000];
        Array.Fill(rom, byte.MaxValue);
        "GP-SPIF-HEADER--0123456789abcdef"u8.CopyTo(rom);
        BinaryPrimitives.WriteUInt32LittleEndian(rom.AsSpan(0x7c), 0x9040);
        BinaryPrimitives.WriteUInt16LittleEndian(rom.AsSpan(0x80), 0xee41);
        return rom;
    }
}
