// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia.Threading;
using GeneralPlus.Hosting;

namespace GeneralPlus.Player;

/// <summary>Hands the emulation thread's reports to the interface thread, without waiting for it.</summary>
internal sealed class InterfaceEvents(IEmulatorEvents target) : IEmulatorEvents
{
    /// <inheritdoc/>
    public void OnStatus(string text) => Dispatcher.UIThread.Post(() => target.OnStatus(text));

    /// <inheritdoc/>
    public void OnStopped(string reason) => Dispatcher.UIThread.Post(() => target.OnStopped(reason));

    /// <inheritdoc/>
    public void OnStats(EmulatorStats stats) => Dispatcher.UIThread.Post(() => target.OnStats(stats));

    /// <inheritdoc/>
    public void OnLinkStatus(LinkStatus status) => Dispatcher.UIThread.Post(() => target.OnLinkStatus(status));

    /// <inheritdoc/>
    public void OnTurnedOver(bool turnedOver) => Dispatcher.UIThread.Post(() => target.OnTurnedOver(turnedOver));

    /// <inheritdoc/>
    public void OnCardReader(bool on) => Dispatcher.UIThread.Post(() => target.OnCardReader(on));

    /// <inheritdoc/>
    public void OnController(ControllerState state) => Dispatcher.UIThread.Post(() => target.OnController(state));

    /// <inheritdoc/>
    public void OnControllerConnected(bool connected) => Dispatcher.UIThread.Post(() => target.OnControllerConnected(connected));

    /// <inheritdoc/>
    public void OnScreenSize(int width, int height) => Dispatcher.UIThread.Post(() => target.OnScreenSize(width, height));
}
