// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;

namespace GeneralPlus.Hosting;

// A game controller. The host's page or window reads it and reports what is held.
public sealed partial class EmulatorClient
{
    private readonly ControllerStick _leftStick = new();
    private readonly ControllerStick _rightStick = new();
    private readonly HashSet<string> _controllerCodes = new(StringComparer.Ordinal);
    private HashSet<ControllerInput> _controllerInputs = [];
    private (HandheldControls Device, ControllerMap Map)? _controllerMap;
    // Let go for the player while still held: each counts again once it was up, and others with the same key at once.
    private readonly HashSet<ControllerInput> _spentInputs = [];
    private bool _startHeld;

    /// <summary>
    /// Whether a dialog is open, set by the interface. Dialogs are the keyboard's and the pointer's
    /// to answer, so the controller holds nothing meanwhile; opening one calls
    /// <see cref="ReleaseController"/>.
    /// </summary>
    public Func<bool> DialogOpen { get; set; } = () => false;

    /// <summary>Whether a game controller is connected.</summary>
    public bool ControllerConnected { get; private set; }

    /// <summary>A controller was connected, or the last one was taken away, which lets go of everything on it.</summary>
    public void OnControllerConnected(bool connected)
    {
        if (connected == ControllerConnected)
        {
            return;
        }
        if (!connected)
        {
            OnController(default);
        }
        ControllerConnected = connected;
        Status = connected ? "Controller connected. How to play shows its buttons." : "Controller disconnected.";
        Changed?.Invoke();
    }

    /// <summary>Lets go of what the controller holds, until its buttons are pressed anew.</summary>
    public void ReleaseController()
    {
        _spentInputs.UnionWith(_controllerInputs);
        foreach (string code in _controllerCodes.ToArray())
        {
            _controllerCodes.Remove(code);
            DriveUnlessHeld(_heldKeys, code, down: false);
        }
    }

    /// <summary>What is held on the controller now: Start pauses, the rest drives the game.</summary>
    public void OnController(ControllerState state)
    {
        bool start = state.Holds(ControllerButton.Start);
        bool pause = start && !_startHeld;
        _startHeld = start;
        if (Controls is null)
        {
            return;
        }
        if (_controllerMap is not { } known || known.Device != Controls)
        {
            _controllerMap = known = (Controls, ControllerMap.For(Controls));
        }
        _controllerInputs = InputsOf(state, known.Map);
        _spentInputs.IntersectWith(_controllerInputs);
        if (DialogOpen())
        {
            _spentInputs.UnionWith(_controllerInputs);
            pause = false;
        }
        HashSet<string> held = CodesHeld(known.Map);
        foreach (string code in _controllerCodes.Except(held).ToArray())
        {
            _controllerCodes.Remove(code);
            DriveUnlessHeld(_heldKeys, code, down: false);
        }
        foreach (string code in held.Except(_controllerCodes).ToArray())
        {
            // Turning the device over lets go of everything held with it.
            if (_spentInputs.IsSupersetOf(_controllerInputs))
            {
                break;
            }
            _controllerCodes.Add(code);
            DriveUnlessHeld(_heldKeys, code, down: true);
        }
        if (pause)
        {
            SetPaused(!Paused);
        }
    }

    private HashSet<ControllerInput> InputsOf(ControllerState state, ControllerMap map)
    {
        var inputs = new HashSet<ControllerInput>();
        foreach (ControllerButton button in Enum.GetValues<ControllerButton>())
        {
            if (state.Holds(button))
            {
                inputs.Add(new ControllerInput(ControllerPart.Buttons, button));
            }
        }
        foreach (ControllerButton direction in _leftStick.Move(state.LeftX, state.LeftY))
        {
            inputs.Add(new ControllerInput(ControllerPart.LeftStick, direction));
        }
        IEnumerable<ControllerButton> right = !map.SwingsWithStick ? _rightStick.Move(state.RightX, state.RightY)
            : _rightStick.Push(state.RightX, state.RightY) is { } side ? [side] : [];
        foreach (ControllerButton direction in right)
        {
            inputs.Add(new ControllerInput(ControllerPart.RightStick, direction));
        }
        return inputs;
    }

    // The keys the held inputs stand for, without those let go for the player.
    private HashSet<string> CodesHeld(ControllerMap map)
    {
        var codes = new HashSet<string>(StringComparer.Ordinal);
        foreach (ControllerInput input in _controllerInputs.Except(_spentInputs))
        {
            bool rubs = input.Part == ControllerPart.RightStick;
            if (rubs && map.SwingsWithStick)
            {
                codes.Add(ControllerMap.SwingCodeFor(input.Button));
                continue;
            }
            if (rubs && !map.RubsWithStick)
            {
                continue;
            }
            if (input.Part == ControllerPart.LeftStick && map.OnlySteersWithStick
                && input.Button is ControllerButton.Up or ControllerButton.Down)
            {
                continue;
            }
            if (map.Codes.TryGetValue(input.Button, out string? code))
            {
                codes.Add(code);
            }
            if (rubs)
            {
                codes.Add("KeyV");
            }
        }
        return codes;
    }

    // A key and a controller button may stand for the same control: it stays held until both are up.
    private void DriveUnlessHeld(HashSet<string> other, string code, bool down)
    {
        if (!other.Contains(code))
        {
            Drive(code, down);
        }
    }

    private void ChooseNextAccessory()
    {
        if (Controls?.Sword is { } sword)
        {
            SelectSword((Sword % sword.Identities.Length) + 1);
        }
        else if (Controls?.Selector is { } selector)
        {
            SelectAccessory((SelectedAccessory + 1) % selector.Choices.Length);
        }
    }
}
