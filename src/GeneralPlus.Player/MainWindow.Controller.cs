// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia.Threading;
using GeneralPlus.Hosting;

namespace GeneralPlus.Player;

// Game controllers.
internal sealed partial class MainWindow
{
    // Well within a frame of the game while there is a controller, and seldom to notice a new one.
    private static readonly TimeSpan ReadInterval = TimeSpan.FromMilliseconds(8);
    private static readonly TimeSpan SearchInterval = TimeSpan.FromMilliseconds(500);

    private readonly DispatcherTimer _controllerTimer = new(DispatcherPriority.Input);
    private readonly Func<IControllerSource?> _openControllers;
    private IControllerSource? _controllers;
    private ControllerState _controllerState;
    private bool _dialogWasOpen;

    private void StartControllers(Func<IControllerSource?> open)
    {
        _controllers = open();
        if (_controllers is null)
        {
            return;
        }
        _controllerTimer.Interval = SearchInterval;
        _controllerTimer.Tick += (_, _) => ReadControllers();
        _controllerTimer.Start();
    }

    private void StopControllers()
    {
        _controllerTimer.Stop();
        _controllers?.Dispose();
        _controllers = null;
    }

    private void ReadControllers()
    {
        if (_controllers is null)
        {
            return;
        }
        ControllerState state = _controllers.Read();
        if (_controllers.Connected != Player.Client.ControllerConnected)
        {
            _controllerTimer.Interval = _controllers.Connected ? ReadInterval : SearchInterval;
            Player.Client.OnControllerConnected(_controllers.Connected);
        }
        if (Player.DialogOpen && !_dialogWasOpen)
        {
            Player.Client.ReleaseController();
        }
        _dialogWasOpen = Player.DialogOpen;
        // A window in the background does not play.
        if (!IsActive)
        {
            state = default;
        }
        if (state != _controllerState)
        {
            _controllerState = state;
            Player.Client.OnController(state);
        }
    }
}
