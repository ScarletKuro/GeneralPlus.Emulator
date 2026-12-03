// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices.JavaScript;

namespace GeneralPlus.Web.Interop;

/// <summary>Entry points wwwroot/js/emulator.js calls, forwarded to the active host.</summary>
internal static partial class BrowserCallbacks
{
    public static IBrowserHost? Host { get; set; }

    [JSExport]
    public static void Frame(double now)
    {
        Host?.OnAnimationFrame(now);
    }

    [JSExport]
    public static bool Key(string code, bool down, bool repeat)
    {
        return Host?.OnKey(code, down, repeat) ?? false;
    }

    [JSExport]
    public static void PageHidden()
    {
        Host?.OnPageHidden();
    }
}
