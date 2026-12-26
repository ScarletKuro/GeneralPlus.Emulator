// SPDX-License-Identifier: GPL-2.0-or-later
using Android.Content;
using Android.Hardware.Input;
using Android.Views;
using GeneralPlus.Devices;
using GeneralPlus.Hosting;

namespace GeneralPlus.Mobile;

/// <summary>
/// Reads game controllers from the activity's events: the web view does not get them, and what
/// nobody takes Android turns into its own keys, such as Back for B, which would leave the app.
/// </summary>
/// <remarks>
/// A controller counts as connected from its first input. Some phones list built-in parts, such as
/// the fingerprint reader, as controllers. Main thread only.
/// </remarks>
internal sealed class ControllerInput : Java.Lang.Object, InputManager.IInputDeviceListener
{
    private const double TriggerPress = 0.5;

    private readonly Action<ControllerState> _report;
    private readonly Action<bool> _reportConnected;
    private readonly HashSet<int> _devices = [];
    private readonly InputManager? _manager;
    // The direction pad and the triggers may arrive as buttons or as axes.
    private int _keys;
    private int _axes;
    private ControllerState _state;

    /// <summary>Reads controllers until <see cref="Stop"/>, reporting what is held and whether any is connected.</summary>
    public ControllerInput(Context context, Action<ControllerState> report, Action<bool> reportConnected)
    {
        _report = report;
        _reportConnected = reportConnected;
        _manager = (InputManager?)context.GetSystemService(Context.InputService);
        _manager?.RegisterInputDeviceListener(this, null);
    }

    /// <summary>Stops watching for controllers taken away.</summary>
    public void Stop() => _manager?.UnregisterInputDeviceListener(this);

    /// <summary>Takes a controller's button; false when the event is not one.</summary>
    public bool OnKey(KeyEvent key)
    {
        if (!IsController(key.Device) || ButtonFor(key.KeyCode) is not { } button)
        {
            return false;
        }
        int bit = 1 << (int)button;
        _keys = key.Action == KeyEventActions.Down ? _keys | bit : _keys & ~bit;
        Report(key.DeviceId, _state with { Buttons = _keys | _axes });
        return true;
    }

    /// <summary>Takes a controller's sticks, triggers and direction pad; false when the event is not theirs.</summary>
    public bool OnMotion(MotionEvent motion)
    {
        if ((motion.Source & InputSourceType.Joystick) != InputSourceType.Joystick || motion.Action != MotionEventActions.Move)
        {
            return false;
        }
        float hatX = motion.GetAxisValue(Axis.HatX);
        float hatY = motion.GetAxisValue(Axis.HatY);
        _axes = Bit(ControllerButton.Left, hatX < -TriggerPress)
            | Bit(ControllerButton.Right, hatX > TriggerPress)
            | Bit(ControllerButton.Up, hatY < -TriggerPress)
            | Bit(ControllerButton.Down, hatY > TriggerPress)
            | Bit(ControllerButton.LeftTrigger, Math.Max(motion.GetAxisValue(Axis.Ltrigger), motion.GetAxisValue(Axis.Brake)) > TriggerPress)
            | Bit(ControllerButton.RightTrigger, Math.Max(motion.GetAxisValue(Axis.Rtrigger), motion.GetAxisValue(Axis.Gas)) > TriggerPress);
        Report(motion.DeviceId, new ControllerState(_keys | _axes, Step(motion, Axis.X), Step(motion, Axis.Y),
            Step(motion, Axis.Z), Step(motion, Axis.Rz)));
        return true;
    }

    /// <summary>Lets go of everything, as when another window takes the input.</summary>
    public void Release()
    {
        _keys = 0;
        _axes = 0;
        if (_state != default)
        {
            _state = default;
            _report(default);
        }
    }

    /// <inheritdoc/>
    public void OnInputDeviceAdded(int deviceId)
    {
    }

    /// <inheritdoc/>
    public void OnInputDeviceChanged(int deviceId)
    {
    }

    /// <inheritdoc/>
    public void OnInputDeviceRemoved(int deviceId)
    {
        if (_devices.Remove(deviceId))
        {
            Release();
            if (_devices.Count == 0)
            {
                _reportConnected(false);
            }
        }
    }

    private void Report(int device, ControllerState state)
    {
        if (_devices.Add(device) && _devices.Count == 1)
        {
            _reportConnected(true);
        }
        if (state != _state)
        {
            _state = state;
            _report(state);
        }
    }

    private static bool IsController(InputDevice? device)
    {
        return device is not null && ((device.Sources & InputSourceType.Gamepad) == InputSourceType.Gamepad
            || (device.Sources & InputSourceType.Joystick) == InputSourceType.Joystick);
    }

    private static int Bit(ControllerButton button, bool held) => held ? 1 << (int)button : 0;

    // In steps of a tenth, as a resting stick trembles.
    private static double Step(MotionEvent motion, Axis axis) => Math.Round(motion.GetAxisValue(axis), 1);

    private static ControllerButton? ButtonFor(Keycode key)
    {
        return key switch
        {
            Keycode.ButtonA => ControllerButton.A,
            Keycode.ButtonB => ControllerButton.B,
            Keycode.ButtonX => ControllerButton.X,
            Keycode.ButtonY => ControllerButton.Y,
            Keycode.ButtonL1 => ControllerButton.LeftShoulder,
            Keycode.ButtonR1 => ControllerButton.RightShoulder,
            Keycode.ButtonL2 => ControllerButton.LeftTrigger,
            Keycode.ButtonR2 => ControllerButton.RightTrigger,
            Keycode.ButtonSelect => ControllerButton.Select,
            Keycode.ButtonStart => ControllerButton.Start,
            Keycode.ButtonThumbl => ControllerButton.LeftStick,
            Keycode.ButtonThumbr => ControllerButton.RightStick,
            Keycode.DpadUp => ControllerButton.Up,
            Keycode.DpadDown => ControllerButton.Down,
            Keycode.DpadLeft => ControllerButton.Left,
            Keycode.DpadRight => ControllerButton.Right,
            _ => null
        };
    }
}
