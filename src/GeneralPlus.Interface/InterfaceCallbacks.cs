// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;
using GeneralPlus.Hosting;
using System.Diagnostics.CodeAnalysis;
using Microsoft.JSInterop;

namespace GeneralPlus.Interface;

/// <summary>What interface.js reports from the page: keys, game controllers, touch input and fullscreen changes.</summary>
public sealed class InterfaceCallbacks
{
    private readonly EmulatorClient _client;
    private readonly Func<Task> _showHelp;

    /// <summary>Callbacks forwarding to <paramref name="client"/>.</summary>
    [DynamicDependency(nameof(Key))]
    [DynamicDependency(nameof(Input))]
    [DynamicDependency(nameof(Touch))]
    [DynamicDependency(nameof(Handle))]
    [DynamicDependency(nameof(Slide))]
    [DynamicDependency(nameof(Shake))]
    [DynamicDependency(nameof(Swing))]
    [DynamicDependency(nameof(Tilt))]
    [DynamicDependency(nameof(Controller))]
    [DynamicDependency(nameof(ControllerConnected))]
    [DynamicDependency(nameof(ScreenMoved))]
    [DynamicDependency(nameof(FullscreenChanged))]
    [DynamicDependency(nameof(Help))]
    public InterfaceCallbacks(EmulatorClient client, Func<Task> showHelp)
    {
        _client = client;
        _showHelp = showHelp;
    }

    /// <summary>A key change by <c>KeyboardEvent.code</c>.</summary>
    [JSInvokable]
    public void Key(string code, bool down, bool repeat)
    {
        _client.OnKey(code, down, repeat);
    }

    /// <summary>A touch or accessible on-screen button press or release.</summary>
    [JSInvokable]
    public void Input(int input, bool down)
    {
        _client.SetInput(input, down);
    }

    /// <summary>Single-contact input on the displayed screen.</summary>
    [JSInvokable]
    public void Touch(int region)
    {
        _client.SetTouchRegion(region);
    }

    /// <summary>The handle clicked round by whole detents.</summary>
    [JSInvokable]
    public void Handle(int detents)
    {
        _client.TurnHandle(detents);
    }

    /// <summary>The stick or sword was dragged to a depth, and let go there when <paramref name="settled"/>.</summary>
    [JSInvokable]
    public void Slide(int depth, bool settled)
    {
        _client.Slide(depth, settled);
    }

    /// <summary>The steering wheel was pulled towards the player, or the sword goes round.</summary>
    [JSInvokable]
    public void Shake()
    {
        _client.Send(new InputCommand(InputActions.MotionShake));
    }

    /// <summary>The sword was flicked: 0 to 3 for left, right, up and down.</summary>
    [JSInvokable]
    public void Swing(int side)
    {
        _client.Send(new InputCommand(InputActions.MotionSwing, side));
    }

    /// <summary>The device is leaned sideways, from -100 (left) to 100 (right).</summary>
    [JSInvokable]
    public void Tilt(int percent)
    {
        _client.SetTilt(percent);
    }

    /// <summary>What is held on the game controllers changed; see <see cref="ControllerState"/>.</summary>
    [JSInvokable]
    public void Controller(int buttons, double leftX, double leftY, double rightX, double rightY)
    {
        _client.OnController(new ControllerState(buttons, leftX, leftY, rightX, rightY));
    }

    /// <summary>The first game controller was connected, or the last one taken away.</summary>
    [JSInvokable]
    public void ControllerConnected(bool connected)
    {
        _client.OnControllerConnected(connected);
    }

    /// <summary>The game screen element moved or changed size, in CSS pixels.</summary>
    [JSInvokable]
    public void ScreenMoved(double x, double y, double width, double height, double pixelRatio)
    {
        _client.SetScreenBounds(new ScreenBounds(x, y, width, height, pixelRatio));
    }

    /// <summary>The page entered or left fullscreen, including through Escape.</summary>
    [JSInvokable]
    public void FullscreenChanged(bool active)
    {
        _client.OnFullscreenChanged(active);
    }

    /// <summary>The help key was pressed; completes when the dialog closes.</summary>
    [JSInvokable]
    public Task Help()
    {
        return _showHelp();
    }
}
