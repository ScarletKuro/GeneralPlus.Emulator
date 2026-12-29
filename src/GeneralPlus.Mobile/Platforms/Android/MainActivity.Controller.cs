// SPDX-License-Identifier: GPL-2.0-or-later
using Android.Views;
using Android.Widget;

namespace GeneralPlus.Mobile;

// Game controllers.
public sealed partial class MainActivity
{
    private ControllerInput? _controllers;

    public override bool DispatchKeyEvent(KeyEvent? e)
    {
        return (e is not null && _controllers?.OnKey(e) == true) || base.DispatchKeyEvent(e);
    }

    public override bool DispatchGenericMotionEvent(MotionEvent? ev)
    {
        return (ev is not null && _controllers?.OnMotion(ev) == true) || base.DispatchGenericMotionEvent(ev);
    }

    protected override void OnDestroy()
    {
        _controllers?.Stop();
        _controllers = null;
        base.OnDestroy();
    }

    private void StartControllers()
    {
        if (IPlatformApplication.Current?.Services.GetService<Hosting.IEmulatorHost>() is not AndroidEmulatorHost host)
        {
            return;
        }
        _controllers = new ControllerInput(this, host.OnController, connected =>
        {
            host.OnControllerConnected(connected);
            // The status line is hidden while the game fills the screen.
            Toast.MakeText(this, connected ? "Controller connected" : "Controller disconnected", ToastLength.Short)?.Show();
        });
    }
}
