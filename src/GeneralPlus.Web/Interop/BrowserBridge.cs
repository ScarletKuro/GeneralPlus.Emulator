// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices.JavaScript;

namespace GeneralPlus.Web.Interop;

/// <summary>Calls into wwwroot/js/emulator.js.</summary>
internal static partial class BrowserBridge
{
    public const string Module = "emulator";
    public const string ModulePath = "../js/emulator.js";

    /// <summary>Attach to the canvas, input and visibility events and start the animation-frame loop.</summary>
    [JSImport("start", Module)]
    public static partial Task Start(string canvasId);

    /// <summary>Present a frame of RGBA bytes.</summary>
    [JSImport("drawFrame", Module)]
    public static partial void DrawFrame([JSMarshalAs<JSType.MemoryView>] Span<byte> rgba, int width, int height);

    /// <summary>Queue one frame of interleaved 16-bit stereo samples at 48 kHz, as bytes.</summary>
    [JSImport("queueAudio", Module)]
    public static partial void QueueAudio([JSMarshalAs<JSType.MemoryView>] Span<byte> samples);

    [JSImport("resumeAudio", Module)]
    public static partial void ResumeAudio();

    [JSImport("setMuted", Module)]
    public static partial void SetMuted(bool muted);

    /// <summary>The stored save container as base64, or null.</summary>
    [JSImport("loadSave", Module)]
    public static partial Task<string?> LoadSave(string key);

    [JSImport("storeSave", Module)]
    public static partial Task StoreSave(string key, [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> container);

    /// <summary>A display preference kept in the browser, or null.</summary>
    [JSImport("loadSetting", Module)]
    public static partial string? LoadSetting(string name);

    [JSImport("storeSetting", Module)]
    public static partial void StoreSetting(string name, string value);
}
