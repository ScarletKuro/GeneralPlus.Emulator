// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Web.Interop;

/// <summary>Receives the browser events that BrowserCallbacks forwards from JavaScript.</summary>
internal interface IBrowserHost
{
    /// <summary>An animation frame, with its timestamp in milliseconds.</summary>
    void OnAnimationFrame(double now);

    /// <summary>A key change by <c>KeyboardEvent.code</c>; returns whether the key is used.</summary>
    bool OnKey(string code, bool down, bool repeat);

    /// <summary>The page was hidden, possibly before closing.</summary>
    void OnPageHidden();
}
