// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;
using GeneralPlus.Hosting;
using SDL;
using static SDL.SDL3;

namespace GeneralPlus.Player;

/// <summary>Reads game controllers through SDL. Everything here belongs to the interface's thread.</summary>
internal sealed unsafe class SdlControllerSource : IControllerSource
{
    // SDL's place for each ControllerButton; the triggers are axes.
    private static readonly (SDL_GamepadButton Place, ControllerButton Button)[] Buttons =
    [
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_SOUTH, ControllerButton.A),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_EAST, ControllerButton.B),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_WEST, ControllerButton.X),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_NORTH, ControllerButton.Y),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_LEFT_SHOULDER, ControllerButton.LeftShoulder),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_RIGHT_SHOULDER, ControllerButton.RightShoulder),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_BACK, ControllerButton.Select),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_START, ControllerButton.Start),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_LEFT_STICK, ControllerButton.LeftStick),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_RIGHT_STICK, ControllerButton.RightStick),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_UP, ControllerButton.Up),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_DOWN, ControllerButton.Down),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_LEFT, ControllerButton.Left),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_RIGHT, ControllerButton.Right)
    ];

    private readonly Dictionary<SDL_JoystickID, IntPtr> _controllers = [];

    private SdlControllerSource()
    {
    }

    /// <inheritdoc/>
    public bool Connected => _controllers.Count != 0;

    /// <summary>Start SDL's controller support, or null when the system has none.</summary>
    public static SdlControllerSource? Open()
    {
        // SDL has no window of its own to see whether the game is in front; the app's window decides that.
        SDL_SetHint(SDL_HINT_JOYSTICK_ALLOW_BACKGROUND_EVENTS, "1");
        return SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_GAMEPAD) ? new SdlControllerSource() : null;
    }

    /// <inheritdoc/>
    public ControllerState Read()
    {
        SDL_Event change;
        while (SDL_PollEvent(&change))
        {
            switch (change.Type)
            {
                case SDL_EventType.SDL_EVENT_GAMEPAD_ADDED:
                    Add(change.gdevice.which);
                    break;
                case SDL_EventType.SDL_EVENT_GAMEPAD_REMOVED:
                    Remove(change.gdevice.which);
                    break;
            }
        }
        var held = new ControllerState();
        foreach (IntPtr controller in _controllers.Values)
        {
            held = Combine(held, StateOf((SDL_Gamepad*)controller));
        }
        return held;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (SDL_JoystickID id in _controllers.Keys.ToArray())
        {
            Remove(id);
        }
        SDL_QuitSubSystem(SDL_InitFlags.SDL_INIT_GAMEPAD);
    }

    private void Add(SDL_JoystickID id)
    {
        SDL_Gamepad* controller = _controllers.ContainsKey(id) ? null : SDL_OpenGamepad(id);
        if (controller is not null)
        {
            _controllers.Add(id, (IntPtr)controller);
        }
    }

    private void Remove(SDL_JoystickID id)
    {
        if (_controllers.Remove(id, out IntPtr controller))
        {
            SDL_CloseGamepad((SDL_Gamepad*)controller);
        }
    }

    private static ControllerState StateOf(SDL_Gamepad* controller)
    {
        int buttons = 0;
        foreach ((SDL_GamepadButton place, ControllerButton button) in Buttons)
        {
            if (SDL_GetGamepadButton(controller, place))
            {
                buttons |= 1 << (int)button;
            }
        }
        if (Axis(controller, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFT_TRIGGER) > 0.5)
        {
            buttons |= 1 << (int)ControllerButton.LeftTrigger;
        }
        if (Axis(controller, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHT_TRIGGER) > 0.5)
        {
            buttons |= 1 << (int)ControllerButton.RightTrigger;
        }
        return new ControllerState(buttons,
            Axis(controller, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTX), Axis(controller, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTY),
            Axis(controller, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHTX), Axis(controller, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHTY));
    }

    private static double Axis(SDL_Gamepad* controller, SDL_GamepadAxis axis)
    {
        return SDL_GetGamepadAxis(controller, axis) / (double)short.MaxValue;
    }

    private static ControllerState Combine(ControllerState one, ControllerState other)
    {
        return new ControllerState(one.Buttons | other.Buttons, Further(one.LeftX, other.LeftX), Further(one.LeftY, other.LeftY),
            Further(one.RightX, other.RightX), Further(one.RightY, other.RightY));
    }

    private static double Further(double one, double other) => Math.Abs(other) > Math.Abs(one) ? other : one;
}
