// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices.JavaScript;
using GeneralPlus.Hosting;
using GeneralPlus.Interface;

namespace GeneralPlus.Web.Interop;

/// <summary>What wwwroot/js/page.js forwards from the emulation worker to the interface.</summary>
internal static partial class PageCallbacks
{
    /// <summary>Where events go; set when the host starts.</summary>
    public static IEmulatorEvents? Events { get; set; }

    [JSExport]
    public static void Status(string text)
    {
        Events?.OnStatus(text);
    }

    [JSExport]
    public static void Stopped(string reason)
    {
        Events?.OnStopped(reason);
    }

    [JSExport]
    public static void ScreenSize(int width, int height)
    {
        Events?.OnScreenSize(width, height);
    }

    [JSExport]
    public static void CardReader(bool on)
    {
        Events?.OnCardReader(on);
    }

    [JSExport]
    public static void LinkStatus(string state, string message)
    {
        Events?.OnLinkStatus(new LinkStatus(Enum.Parse<LinkState>(state), message));
    }

    [JSExport]
    public static void TurnedOver(bool turnedOver)
    {
        Events?.OnTurnedOver(turnedOver);
    }

    [JSExport]
    public static void Stats(double framesPerSecond, double averageFrameTime, double worstFrameTime, double worstGap, int collections,
        double allocatedKilobytes)
    {
        Events?.OnStats(new EmulatorStats(framesPerSecond, averageFrameTime, worstFrameTime, worstGap, collections, allocatedKilobytes));
    }
}
