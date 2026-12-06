// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices.JavaScript;

namespace GeneralPlus.Web.Interop;

/// <summary>Entry points wwwroot/js/page.js calls, forwarded to the active host.</summary>
internal static partial class PageCallbacks
{
    public static IPageHost? Host { get; set; }

    [JSExport]
    public static bool Key(string code, bool down, bool repeat)
    {
        return Host?.OnKey(code, down, repeat) ?? false;
    }

    [JSExport]
    public static void Input(int input, bool down)
    {
        Host?.OnInput(input, down);
    }

    [JSExport]
    public static void FullscreenChanged(bool active)
    {
        Host?.OnFullscreenChanged(active);
    }

    [JSExport]
    public static void Status(string text)
    {
        Host?.OnStatus(text);
    }

    [JSExport]
    public static void Stopped(string reason)
    {
        Host?.OnStopped(reason);
    }

    [JSExport]
    public static void Stats(double framesPerSecond, double averageFrameTime, double worstFrameTime, double worstGap, int collections,
        double allocatedKilobytes)
    {
        Host?.OnStats(framesPerSecond, averageFrameTime, worstFrameTime, worstGap, collections, allocatedKilobytes);
    }
}
