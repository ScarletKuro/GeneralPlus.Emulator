// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices.JavaScript;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Web.Compilation;
using GeneralPlus.Web.Emulation;

namespace GeneralPlus.Web.Interop;

/// <summary>
/// Entry points wwwroot/js/worker.js calls in the emulation worker's .NET
/// runtime, which runs no Main: commands from the page and animation frames.
/// </summary>
internal static partial class WorkerCallbacks
{
    private static WorkerEmulator? _emulator;

    private static WorkerEmulator Emulator => _emulator ?? throw new InvalidOperationException("The worker has no device profiles yet.");

    /// <summary>Receive the device profiles the page loaded, as file names and JSON texts.</summary>
    [JSExport]
    public static void Initialize(string[] names, string[] texts)
    {
        var catalog = DeviceProfileCatalog.Load(names.Zip(texts));
        // Guest code runs as generated WebAssembly where the runtime allows it.
        BrowserCodeHost? compiledCode = BrowserCodeHost.Create();
        Console.WriteLine(compiledCode is null ? "Compiled code: unavailable" : "Compiled code: available");
        _emulator = new WorkerEmulator(catalog, compiledCode);
    }

    /// <summary>Open a ROM image; returns the status line, or rejects with the reason it could not open.</summary>
    [JSExport]
    public static Task<string> Open(byte[] rom)
    {
        return Emulator.OpenAsync(rom);
    }

    /// <summary>Continue the open game from a save container; returns the status line, or rejects with the reason.</summary>
    [JSExport]
    public static Task<string> ImportSave(byte[] container)
    {
        return Emulator.ImportSaveAsync(container);
    }

    /// <summary>Save and send the container to the page as a file; rejects when no game is open.</summary>
    [JSExport]
    public static Task ExportSave()
    {
        return Emulator.ExportSaveAsync();
    }

    [JSExport]
    public static void Frame(double now)
    {
        _emulator?.OnAnimationFrame(now);
    }

    [JSExport]
    public static void SetInput(int input, bool down)
    {
        _emulator?.SetInput(input, down);
    }

    [JSExport]
    public static void SetPaused(bool paused)
    {
        _emulator?.SetPaused(paused);
    }

    [JSExport]
    public static void SetMuted(bool muted)
    {
        _emulator?.SetMuted(muted);
    }

    [JSExport]
    public static void Save()
    {
        _ = _emulator?.SaveAsync();
    }
}
