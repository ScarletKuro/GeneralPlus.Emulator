// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices.JavaScript;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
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

    /// <summary>
    /// Receive the device profiles the page loaded, as file names and JSON
    /// texts, and whether the player wants compiled code; returns whether
    /// this browser can run it.
    /// </summary>
    [JSExport]
    public static bool Initialize(string[] names, string[] texts, bool compiledCode)
    {
        var catalog = DeviceProfileCatalog.Load(names.Zip(texts));
        // Guest code runs as generated WebAssembly where the runtime allows it.
        BrowserBlockCompiler? compiler = BrowserBlockCompiler.Create();
        Console.WriteLine(compiler is null ? "Compiled code: unavailable" : "Compiled code: available");
        _emulator = new WorkerEmulator(catalog, compiler, compiledCode);
        return compiler is not null;
    }

    /// <summary>
    /// Open a ROM image; returns the status line, null when the running game could not be saved and
    /// stays open, or rejects with the reason the image could not open.
    /// </summary>
    [JSExport]
    public static Task<string?> Open(byte[] rom, string sha1, string sha256, string profile, bool discardUnsaved)
    {
        return Emulator.OpenAsync(new RomImage(rom, new RomFingerprint(sha1, sha256)), profile, discardUnsaved);
    }

    [JSExport]
    public static Task<string> SelectProfile(string profile)
    {
        return Emulator.SelectProfileAsync(profile);
    }

    /// <summary>Continue the open game from a save container; returns the status line, or rejects with the reason.</summary>
    /// <summary>The player's own profiles, in place of those given before.</summary>
    [JSExport]
    public static void UseImportedProfiles(string[] names, string[] texts)
    {
        Emulator.UseImportedProfiles(names.Zip(texts));
    }

    [JSExport]
    public static Task<string> ImportSave(byte[] container)
    {
        return Emulator.ImportSaveAsync(container);
    }

    [JSExport]
    public static Task<bool> HasPreviousSave()
    {
        return Emulator.HasPreviousSaveAsync();
    }

    [JSExport]
    public static Task<string> RestorePreviousSave()
    {
        return Emulator.RestorePreviousSaveAsync();
    }

    [JSExport]
    public static Task<string> ColdBoot()
    {
        return Emulator.ColdBootAsync();
    }

    /// <summary>Save and send the container to the page as a file; rejects when no game is open.</summary>
    [JSExport]
    public static Task ExportSave()
    {
        return Emulator.ExportSaveAsync();
    }

    [JSExport]
    public static async Task<string> Card(byte[] bytes)
    {
        var command = System.Text.Json.JsonSerializer.Deserialize(bytes, Devices.CardJsonContext.Default.CardCommand)
            ?? throw new InvalidDataException("Invalid card request.");
        var result = await Emulator.CardAsync(command);
        return System.Text.Json.JsonSerializer.Serialize(result, Devices.CardJsonContext.Default.CardSlotState);
    }

    [JSExport]
    public static void Frame(double now)
    {
        _emulator?.OnAnimationFrame(now);
    }

    [JSExport]
    public static void SetInput(int input, bool down, double age)
    {
        _emulator?.SetInput(input, down, age);
    }

    [JSExport]
    public static void SetTouchRegion(int region)
    {
        _emulator?.SetTouchRegion(region);
    }

    [JSExport]
    public static void SelectAccessory(int index)
    {
        _emulator?.SelectAccessory(index);
    }

    [JSExport]
    public static void SendInput(string action, int value)
    {
        _emulator?.SendInput(new InputCommand(action, value));
    }

    [JSExport]
    public static void SetMotionActivity(int activity)
    {
        _emulator?.SetMotionActivity(activity);
    }

    [JSExport]
    public static void FollowPhone(int right, int top, int front, int aroundRight, int aroundTop, int aroundFront, int milliseconds)
    {
        _emulator?.FollowPhone(new PhoneMotion(right, top, front, aroundRight, aroundTop, aroundFront, milliseconds));
    }

    [JSExport]
    public static bool LinkWaits()
    {
        return _emulator?.LinkWaits == true;
    }

    [JSExport]
    public static void SetLinked(bool linked, bool canWait)
    {
        _emulator?.SetLinked(linked, canWait);
    }

    [JSExport]
    public static void ReceiveLinkPacket(byte[] packet)
    {
        _emulator?.ReceiveLinkPacket(packet);
    }

    [JSExport]
    public static void TurnHandle(int detents)
    {
        _emulator?.TurnHandle(detents);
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
    public static void SetCompiledCode(bool enabled)
    {
        _emulator?.SetCompiledCode(enabled);
    }

    [JSExport]
    public static void Save()
    {
        _ = _emulator?.SaveAsync();
    }
}
