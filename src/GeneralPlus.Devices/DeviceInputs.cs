// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Hardware;

namespace GeneralPlus.Devices;

/// <summary>Shared device actions for interactive hosts, recordings and headless replays.</summary>
public sealed class DeviceInputs
{
    private static readonly string[] Directions = ["left", "right", "up", "down"];
    private readonly Gpl951xx _machine;
    private readonly HandheldControls _controls;
    private readonly bool[] _directions = new bool[4];

    /// <summary>Active sword encoder, when present.</summary>
    public SwordInput? Sword { get; }
    /// <summary>Active motion model, when present.</summary>
    public MotionInput? Motion { get; }
    /// <summary>Active rotary encoder, when present.</summary>
    public RotaryInput? Rotary { get; }
    /// <summary>Called after an action is successfully applied; hosts can record it at the next frame boundary.</summary>
    public Action<InputCommand>? Applied { get; set; }

    /// <summary>Connects the profile's timed input models to an already configured machine.</summary>
    public DeviceInputs(Gpl951xx machine, HandheldControls controls)
    {
        _machine = machine;
        _controls = controls;
        Sword = controls.Definition.Sword is SwordProfile sword ? new SwordInput(sword) : null;
        Motion = controls.HasMotion ? new MotionInput() : null;
        Rotary = controls.Definition.Rotary is RotaryProfile rotary ? new RotaryInput(rotary) : null;
        Sword?.Reset(machine);
        if (controls.HasSelector)
        {
            SelectAccessory(0);
        }
        if (Sword is not null || Motion is not null || Rotary is not null)
        {
            machine.SampleInputs = Sample;
        }
        else
        {
            machine.SampleInputs = null;
        }
    }

    /// <summary>Validates and applies a semantic action. Unsupported device actions fail explicitly.</summary>
    public void Apply(InputCommand command)
    {
        string action = command.Action;
        int value = command.Value;
        if (action.StartsWith("button.", StringComparison.Ordinal))
        {
            int button = _controls.ButtonIndex(action[7..]);
            Require(button >= 0, action);
            _controls.SetButton(_machine, button, Held(value));
        }
        else if (action.StartsWith("direction.", StringComparison.Ordinal))
        {
            int direction = Array.IndexOf(Directions, action[10..]);
            Require(direction >= 0 && _controls.HasDirections, action);
            bool down = Held(value);
            _directions[direction] = down;
            _controls.SetDirection(_machine, direction, down);
            Motion?.SetDirection(direction, down);
            if (Rotary is not null)
            {
                Rotary.Direction = (_directions[1] ? 1 : 0) - (_directions[0] ? 1 : 0);
            }
        }
        else
        {
            switch (action)
            {
                case "finger.contact":
                    Require(_controls.HasFinger, action);
                    _controls.SetButton(_machine, 3, Held(value));
                    break;
                case "microphone":
                    Require(_controls.HasMicrophone, action);
                    _machine.MicrophoneSample = Held(value) ? _controls.Definition.Microphone!.Level!.Value : (short)0;
                    break;
                case "microphone.level":
                    Require(_controls.HasMicrophone && value is >= short.MinValue and <= short.MaxValue, action);
                    _machine.MicrophoneSample = (short)value;
                    break;
                case "motion.shake":
                case "motion.throw":
                    Require(Motion is not null && value == 1, action);
                    Motion!.Gesture(action == "motion.throw", _machine.Cycles);
                    break;
                case "rotary.direction":
                    Require(Rotary is not null && value is >= -1 and <= 1, action);
                    Rotary!.Direction = value;
                    break;
                case "sword.select":
                    Require(Sword is not null && Sword.SelectSword(value), action);
                    break;
                case "sword.depth":
                    Require(Sword is not null && value >= 0 && value <= Sword.MaximumDepth, action);
                    Sword!.MoveTo(value);
                    break;
                case "sword.hold":
                    Require(Sword is not null, action);
                    Sword!.MoveTo(Held(value) ? Sword.MaximumDepth : 0);
                    break;
                case "selector.select":
                    SelectAccessory(value);
                    break;
                case "release":
                    Require(value == 1, action);
                    Release();
                    break;
                default:
                    throw new ArgumentException($"Unknown device action '{action}'.");
            }
        }
        Applied?.Invoke(command);
    }

    /// <summary>Releases held inputs and cancels motion, holding a sword at its current depth.</summary>
    public void Release()
    {
        Array.Clear(_directions);
        _controls.Release(_machine);
        _machine.MicrophoneSample = 0;
        Motion?.Stop();
        Sword?.Stop();
        if (Rotary is not null)
        {
            Rotary.Direction = 0;
        }
    }

    private void SelectAccessory(int index)
    {
        SelectorProfile? profile = _controls.Definition.Selector;
        Require(profile is not null && index >= 0 && index < profile.Choices.Length, "selector.select");
        int value = profile!.Choices[index].Value;
        for (int bit = 0; bit < profile.Pins.Length; bit++)
        {
            InputSignal pin = profile.Pins[bit];
            bool active = (value & (1 << bit)) != 0;
            _machine.SetInputDefault(pin.Port![0] - 'A', pin.Bit!.Value, pin.ActiveLow!.Value ? !active : active);
        }
    }

    private void Sample(ulong cycles)
    {
        Sword?.Sample(_machine, cycles);
        Motion?.Sample(_machine, cycles);
        Rotary?.Sample(_machine, cycles);
    }

    private static bool Held(int value)
    {
        if (value is not (0 or 1))
        {
            throw new ArgumentException("Held input values must be 0 or 1.");
        }
        return value != 0;
    }

    private void Require(bool condition, string action)
    {
        if (!condition)
        {
            throw new ArgumentException($"Invalid or unsupported action '{action}' for {_controls.Id}.");
        }
    }
}
