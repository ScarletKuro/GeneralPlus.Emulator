// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;

namespace GeneralPlus.Hosting;

// A game controller. The host's page or window reads it and reports what is held.
public sealed partial class EmulatorClient
{
    private readonly ControllerStick _leftStick = new();
    private readonly ControllerStick _rightStick = new();
    private readonly HashSet<string> _controllerCodes = new(StringComparer.Ordinal);
    // Let go for the player while the button stayed down: it counts again once it was up.
    private readonly HashSet<string> _spentCodes = new(StringComparer.Ordinal);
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
        foreach (string code in _controllerCodes.ToArray())
        {
            _controllerCodes.Remove(code);
            _spentCodes.Add(code);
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
        HashSet<string> held = CodesFor(state, ControllerMap.For(Controls));
        _spentCodes.IntersectWith(held);
        if (DialogOpen())
        {
            _spentCodes.UnionWith(held);
            pause = false;
        }
        held.ExceptWith(_spentCodes);
        foreach (string code in _controllerCodes.Except(held).ToArray())
        {
            _controllerCodes.Remove(code);
            DriveUnlessHeld(_heldKeys, code, down: false);
        }
        foreach (string code in held.Except(_controllerCodes).ToArray())
        {
            _controllerCodes.Add(code);
            DriveUnlessHeld(_heldKeys, code, down: true);
        }
        if (pause)
        {
            SetPaused(!Paused);
        }
    }

    private HashSet<string> CodesFor(ControllerState state, ControllerMap map)
    {
        HashSet<ControllerButton> buttons = [.. map.Codes.Keys.Where(state.Holds)];
        buttons.UnionWith(_leftStick.Move(state.LeftX, state.LeftY));
        ControllerButton[] rub = [.. _rightStick.Move(state.RightX, state.RightY)];
        bool rubs = map.RubsWithStick && rub.Length != 0;
        if (rubs)
        {
            buttons.UnionWith(rub);
        }
        var held = new HashSet<string>(StringComparer.Ordinal);
        foreach (ControllerButton button in buttons)
        {
            if (map.Codes.TryGetValue(button, out string? code))
            {
                held.Add(code);
            }
        }
        if (rubs)
        {
            held.Add("KeyV");
        }
        return held;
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
            SelectSword(Sword % sword.Identities.Length + 1);
        }
        else if (Controls?.Selector is { } selector)
        {
            SelectAccessory((SelectedAccessory + 1) % selector.Choices.Length);
        }
    }
}
