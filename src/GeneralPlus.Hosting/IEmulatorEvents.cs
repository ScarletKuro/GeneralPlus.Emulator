// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Hosting;

/// <summary>What an emulator host reports to the interface, from any thread.</summary>
public interface IEmulatorEvents
{
    /// <summary>A status line, such as the open game's name or a save result.</summary>
    void OnStatus(string text);

    /// <summary>Emulation stopped with a fault.</summary>
    void OnStopped(string reason);

    /// <summary>The last second's frame rate, frame times and garbage-collection figures.</summary>
    void OnStats(EmulatorStats stats);

    /// <summary>The device link changed state; may be called from any thread.</summary>
    /// <param name="status">The new status.</param>
    void OnLinkStatus(LinkStatus status);

    /// <summary>The player turned the phone itself upside down, or back, while it moves the device.</summary>
    void OnTurnedOver(bool turnedOver);

    /// <summary>The game switched the device's barcode reader on or off; it starts off.</summary>
    void OnCardReader(bool on);

    /// <summary>What is held on the game controllers changed. For hosts that read them, on the interface's thread.</summary>
    void OnController(ControllerState state);

    /// <summary>The first game controller was connected, or the last one taken away; on the interface's thread.</summary>
    void OnControllerConnected(bool connected);

    /// <summary>
    /// The display's size changed: the game sets it when it programs the display
    /// controller, so it is known only once frames arrive.
    /// </summary>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    void OnScreenSize(int width, int height);
}
