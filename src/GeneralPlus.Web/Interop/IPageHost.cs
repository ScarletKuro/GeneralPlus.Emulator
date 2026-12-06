// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Web.Interop;

/// <summary>Receives the events that PageCallbacks forwards from the page and the emulation worker.</summary>
internal interface IPageHost
{
    /// <summary>A key change by <c>KeyboardEvent.code</c>; returns whether the key is used.</summary>
    bool OnKey(string code, bool down, bool repeat);

    /// <summary>A touch or accessible on-screen button press or release.</summary>
    void OnInput(int input, bool down);

    /// <summary>The browser entered or left fullscreen, including through Escape.</summary>
    void OnFullscreenChanged(bool active);

    /// <summary>A status line from the worker.</summary>
    void OnStatus(string text);

    /// <summary>Emulation stopped with a fault.</summary>
    void OnStopped(string reason);

    /// <summary>The last second's frame rate, frame times and garbage-collection figures from the worker.</summary>
    void OnStats(double framesPerSecond, double averageFrameTime, double worstFrameTime, double worstGap, int collections,
        double allocatedKilobytes);
}
