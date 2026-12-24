// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices.JavaScript;

namespace GeneralPlus.Web.Interop;

/// <summary>
/// Calls into wwwroot/js/page.js, the page's browser host: the emulation
/// worker, its audio and downloads (WebEmulatorHost).
/// </summary>
internal static partial class PageBridge
{
    public const string Module = "page";
    public const string ModulePath = "../js/page.js";

    /// <summary>Start the emulation worker with the device profiles; resolves with whether it can run compiled code.</summary>
    [JSImport("start", Module)]
    public static partial Task<bool> Start(string canvasId, string[] profileNames, string[] profileTexts, bool compiledCode);

    /// <summary>Open a game image in the worker; resolves with the status line.</summary>
    [JSImport("openGame", Module)]
    public static partial Task<string?> OpenGame(byte[] rom, string profile, bool discardUnsaved);

    [JSImport("selectProfile", Module)]
    public static partial Task<string> SelectProfile(string profile);

    /// <summary>Continue the open game from a save container; resolves with the status line.</summary>
    [JSImport("importSave", Module)]
    public static partial Task<string> ImportSave(byte[] container);

    [JSImport("hasPreviousSave", Module)]
    public static partial Task<bool> HasPreviousSave();

    [JSImport("restorePreviousSave", Module)]
    public static partial Task<string> RestorePreviousSave();

    [JSImport("coldBoot", Module)]
    public static partial Task<string> ColdBoot();

    /// <summary>Save, then download the save container.</summary>
    [JSImport("exportSave", Module)]
    public static partial Task ExportSave();

    [JSImport("card", Module)]
    public static partial Task<string> Card(byte[] command);

    [JSImport("setInput", Module)]
    public static partial void SetInput(int input, bool down);

    [JSImport("setTouchRegion", Module)]
    public static partial void SetTouchRegion(int region);

    [JSImport("selectAccessory", Module)]
    public static partial void SelectAccessory(int index);

    [JSImport("swipeBarcode", Module)]
    public static partial void SwipeBarcode(int number);

    [JSImport("sendInput", Module)]
    public static partial void SendInput(string action, int value);

    [JSImport("setDeviceMotionEnabled", Module)]
    public static partial Task<int> SetDeviceMotionEnabled(bool enabled, bool requestPermission);

    [JSImport("turnHandle", Module)]
    public static partial void TurnHandle(int detents);

    [JSImport("setPaused", Module)]
    public static partial void SetPaused(bool paused);

    [JSImport("setMuted", Module)]
    public static partial void SetMuted(bool muted);

    [JSImport("save", Module)]
    public static partial void Save();

    [JSImport("setCompiledCode", Module)]
    public static partial void SetCompiledCode(bool enabled);
}
