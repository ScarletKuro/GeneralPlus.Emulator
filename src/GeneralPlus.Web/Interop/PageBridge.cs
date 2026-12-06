// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices.JavaScript;

namespace GeneralPlus.Web.Interop;

/// <summary>Calls from the page's .NET runtime into wwwroot/js/page.js.</summary>
internal static partial class PageBridge
{
    public const string Module = "page";
    public const string ModulePath = "../js/page.js";

    /// <summary>
    /// Start the emulation worker with the canvas, the audio worklet and the
    /// device profiles, and attach to keyboard and visibility events.
    /// </summary>
    [JSImport("start", Module)]
    public static partial Task Start(string canvasId, string[] profileNames, string[] profileTexts);

    /// <summary>Open a ROM image in the worker; returns its status line or rejects with the reason.</summary>
    [JSImport("openGame", Module)]
    public static partial Task<string> OpenGame(byte[] rom);

    /// <summary>Continue the open game from a save container; returns the status line or rejects with the reason.</summary>
    [JSImport("importSave", Module)]
    public static partial Task<string> ImportSave(byte[] container);

    /// <summary>Save the open game and download its save container.</summary>
    [JSImport("exportSave", Module)]
    public static partial Task ExportSave();

    [JSImport("setInput", Module)]
    public static partial void SetInput(int input, bool down);

    [JSImport("setPaused", Module)]
    public static partial void SetPaused(bool paused);

    [JSImport("setMuted", Module)]
    public static partial void SetMuted(bool muted);

    [JSImport("save", Module)]
    public static partial void Save();

    /// <summary>Start audio, which browsers only allow after a user gesture.</summary>
    [JSImport("resumeAudio", Module)]
    public static partial void ResumeAudio();

    [JSImport("setJoystickRepeat", Module)]
    public static partial void SetJoystickRepeat(bool enabled);

    [JSImport("fullscreenAvailable", Module)]
    public static partial bool FullscreenAvailable();

    [JSImport("toggleFullscreen", Module)]
    public static partial Task ToggleFullscreen();

    /// <summary>A display preference kept in the browser, or null.</summary>
    [JSImport("loadSetting", Module)]
    public static partial string? LoadSetting(string name);

    [JSImport("storeSetting", Module)]
    public static partial void StoreSetting(string name, string value);
}
