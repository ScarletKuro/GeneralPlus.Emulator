// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using GeneralPlus.Core.Machine;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices;

/// <summary>
/// The device actions of a board, shared by interactive hosts, recordings and
/// headless replays: buttons, directions and the accessories (finger pad,
/// microphone, motion sensor, rotary encoder, sword and selector).
/// </summary>
/// <remarks>
/// Hosts call the typed methods; recordings and scenarios store the same
/// actions as <see cref="InputCommand"/>s, which <see cref="Apply"/> turns back
/// into those calls. Every applied action is reported through
/// <see cref="Applied"/> in its stored form. Actions a board does not support
/// fail explicitly.
/// </remarks>
public sealed class DeviceInputs
{
    private readonly IInputPins _pins;
    private readonly IAccessoryMachine? _accessories;
    private readonly ITimedInputMachine? _timed;
    private IAccessoryMachine Accessories => _accessories
        ?? throw new NotSupportedException("This chip does not support timed accessories.");
    private readonly HandheldControls _controls;
    private readonly bool[] _directions = new bool[4];
    private int _motionActivity;
    private bool _motionHeld;

    /// <summary>Connects the profile's timed input models to an already configured machine.</summary>
    public DeviceInputs(IInputPins machine, HandheldControls controls)
    {
        _pins = machine;
        _accessories = machine as IAccessoryMachine;
        _timed = machine as ITimedInputMachine;
        _controls = controls;
        Sword = controls.Sword is { } sword ? new SwordInput(sword) : null;
        Motion = controls.Motion is not null ? new MotionInput() : null;
        Movement = controls.MotionContact is { } contact ? new MotionContactInput(contact) : null;
        Touch = controls.TouchScreen is { } touch ? new TouchInput(touch) : null;
        Barcode = controls.BarcodeReader is { } reader ? new BarcodeInput(reader) : null;
        RotaryProfile? rotary = controls.Rotary ?? controls.Selector?.Encoder;
        Rotary = rotary is not null ? new RotaryInput(rotary) : null;
        if (controls.Selector?.Encoder is not null)
        {
            Debug.Assert(Rotary is not null);
            Rotary.Reset(Accessories);
        }
        Sword?.Reset(Accessories);
        if (controls.Selector is not null)
        {
            SelectAccessory(0);
        }
        UpdateSampling();
    }

    // Input ticks interrupt compiled execution, so the callback stays only while a model uses it.
    private void UpdateSampling()
    {
        if (_timed is null)
        {
            return;
        }
        bool needed = Sword is not null || Motion is not null || Rotary is not null || Touch is not null
            || Movement is not null || Barcode is { Moving: true };
        _timed.SampleInputs = needed ? Sample : null;
    }

    /// <summary>The barcode reader's card slot, or null.</summary>
    public BarcodeInput? Barcode { get; }

    /// <summary>
    /// Swipes a numbered card through the barcode reader. Returns false, without
    /// an effect, while the previous card is still passing.
    /// </summary>
    public bool TrySwipeBarcode(int number)
    {
        Require(Barcode is not null && number >= 1 && number <= _controls.BarcodeReader?.CardCount, InputActions.BarcodeSwipe);
        if (Barcode.Moving)
        {
            return false;
        }
        Barcode.Swipe(number);
        UpdateSampling();
        Applied?.Invoke(new InputCommand(InputActions.BarcodeSwipe, number));
        return true;
    }

    private void StopBarcode()
    {
        if (Barcode is { Moving: true })
        {
            Barcode.Stop(_pins);
            UpdateSampling();
        }
    }

    /// <summary>Active movement-contact detector, when present.</summary>
    public MotionContactInput? Movement { get; }

    /// <summary>Measured host movement, zero to 1000.</summary>
    public void SetMotionActivity(int activity)
    {
        Require(Movement is not null && activity is >= 0 and <= 1000, InputActions.MotionActivity);
        _motionActivity = activity;
        Movement.SetActivity(Accessories, _motionHeld ? 1000 : activity);
        Applied?.Invoke(new InputCommand(InputActions.MotionActivity, activity));
    }

    /// <summary>Hold to move continuously; releasing retains any physical sensor movement.</summary>
    public void SetMotionHold(bool held)
    {
        Require(Movement is not null, InputActions.MotionHold);
        _motionHeld = held;
        Movement.SetActivity(Accessories, held ? 1000 : _motionActivity);
        Report(InputActions.MotionHold, held);
    }

    private void StopMovement()
    {
        _motionHeld = false;
        _motionActivity = 0;
        Movement?.Stop(Accessories);
    }

    /// <summary>Active sword encoder, when present.</summary>
    public SwordInput? Sword { get; }

    /// <summary>Active motion model, when present.</summary>
    public MotionInput? Motion { get; }
    /// <summary>Active capacitive screen contact model, when present.</summary>
    public TouchInput? Touch { get; }

    /// <summary>Touch region 1–4 in screen order, or zero to release.</summary>
    public void SetTouchRegion(int region)
    {
        Require(Touch is not null && region is >= 0 and <= 4, InputActions.TouchRegion);
        Touch.SetRegion(Accessories, region);
        Applied?.Invoke(new InputCommand(InputActions.TouchRegion, region));
    }

    /// <summary>Active quadrature encoder for a crank or sliding accessory, when present.</summary>
    public RotaryInput? Rotary { get; }

    /// <summary>The selected accessory choice on boards with a selector, or -1.</summary>
    public int SelectedAccessory { get; private set; } = -1;

    /// <summary>Called after an action is applied, in its stored form; hosts can record it at the next frame boundary.</summary>
    public Action<InputCommand>? Applied { get; set; }

    /// <summary>Presses or releases a profile button by slot, below <see cref="HandheldControls.ButtonCount"/>.</summary>
    public void SetButton(int button, bool down)
    {
        Require(button >= 0 && button < _controls.ButtonCount, $"button slot {button}");
        _controls.SetButton(_pins, button, down);
        Report(InputActions.Button(_controls.ButtonId(button)), down);
    }

    /// <summary>Presses or releases a direction: 0 left, 1 right, 2 up, 3 down.</summary>
    /// <remarks>On motion and rotary boards the directions drive those models instead of GPIO contacts.</remarks>
    public void SetDirection(int direction, bool down)
    {
        Require(direction is >= 0 and < 4 && _controls.HasDirections, $"direction {direction}");
        _directions[direction] = down;
        if (_controls.Lever is not null)
        {
            _controls.SetDirection(_pins, 0, _directions[0] && !_directions[1]);
            _controls.SetDirection(_pins, 1, _directions[1] && !_directions[0]);
        }
        else
        {
            _controls.SetDirection(_pins, direction, down);
        }
        Motion?.SetDirection(direction, down);
        if (Rotary is not null)
        {
            if (_controls.Rotary is { } rotary)
            {
                Rotary.SetSpeed(rotary.TransitionsPerSecond, Accessories);
            }
            Rotary.Direction = _controls.Selector is not null
                ? (SelectedAccessory > 0 ? (_directions[3] ? 1 : 0) - (_directions[2] ? 1 : 0) : 0)
                : (_directions[1] ? 1 : 0) - (_directions[0] ? 1 : 0);
        }
        Report(InputActions.Direction(direction), down);
    }

    /// <summary>Touches or lifts the finger pad's contact.</summary>
    public void SetFingerContact(bool down)
    {
        Require(_controls.Finger is not null, InputActions.FingerContact);
        _controls.SetButton(_pins, 3, down);
        Report(InputActions.FingerContact, down);
    }

    /// <summary>Makes the microphone hear sound at the profile's level, or silence.</summary>
    public void SetMicrophone(bool sounding)
    {
        MicrophoneProfile? microphone = _controls.Microphone;
        Require(microphone is not null, InputActions.Microphone);
        Accessories.MicrophoneSample = sounding ? microphone.Level.GetValueOrDefault() : (short)0;
        foreach (InputSignal signal in microphone.Signals)
        {
            signal.Apply(_pins, sounding);
        }
        Report(InputActions.Microphone, sounding);
    }

    /// <summary>Sets the microphone's signed ADC sample directly.</summary>
    public void SetMicrophoneLevel(short level)
    {
        MicrophoneProfile? microphone = _controls.Microphone;
        Require(microphone is not null, InputActions.MicrophoneLevel);
        Accessories.MicrophoneSample = level;
        foreach (InputSignal signal in microphone.Signals)
        {
            signal.Apply(_pins, level != 0);
        }
        Applied?.Invoke(new InputCommand(InputActions.MicrophoneLevel, level));
    }

    /// <summary>Starts a shake or throw gesture on the motion sensor.</summary>
    public void Gesture(bool throwing)
    {
        Require(Motion is not null, throwing ? InputActions.MotionThrow : InputActions.MotionShake);
        Motion.Gesture(throwing, Accessories.Cycles);
        Applied?.Invoke(new InputCommand(throwing ? InputActions.MotionThrow : InputActions.MotionShake));
    }

    /// <summary>Turns the rotary encoder: -1 one way, 1 the other, 0 to stop.</summary>
    public void SetRotaryDirection(int direction)
    {
        Require(Rotary is not null && direction is >= -1 and <= 1
            && (_controls.Selector is null || SelectedAccessory > 0 || direction == 0), InputActions.RotaryDirection);
        Rotary.Direction = direction;
        Applied?.Invoke(new InputCommand(InputActions.RotaryDirection, direction));
    }

    /// <summary>Sets a rotating handle's speed in contact transitions per emulated second.</summary>
    public void SetRotarySpeed(int transitionsPerSecond)
    {
        Require(_controls.Rotary is not null && Rotary is not null
            && transitionsPerSecond is >= 1 and <= 48000, InputActions.RotarySpeed);
        Rotary.SetSpeed(transitionsPerSecond, Accessories);
        Applied?.Invoke(new InputCommand(InputActions.RotarySpeed, transitionsPerSecond));
    }

    /// <summary>Moves the handle by a finite number of encoder edges.</summary>
    public void TurnRotary(int steps)
    {
        Require(_controls.Rotary is not null && Rotary is not null && steps is >= -48000 and <= 48000, InputActions.RotaryTurn);
        Rotary.TurnBy(steps);
        Applied?.Invoke(new InputCommand(InputActions.RotaryTurn, steps));
    }

    /// <summary>
    /// Selects the identity the sword reports on its next insertion. Returns
    /// false, changing nothing, while the sword is inserted or for an unknown identity.
    /// </summary>
    public bool TrySelectSword(int sword)
    {
        Require(Sword is not null, InputActions.SwordSelect);
        if (!Sword.SelectSword(sword))
        {
            return false;
        }
        Applied?.Invoke(new InputCommand(InputActions.SwordSelect, sword));
        return true;
    }

    /// <summary>Moves the sword towards a depth, clamped to 0 through its maximum; 0 withdraws it.</summary>
    public void MoveSword(int depth)
    {
        Require(Sword is not null, InputActions.SwordDepth);
        int target = Math.Clamp(depth, 0, Sword.MaximumDepth);
        Sword.MoveTo(target);
        Applied?.Invoke(new InputCommand(InputActions.SwordDepth, target));
    }

    /// <summary>Inserts the sword fully, or withdraws it.</summary>
    public void HoldSword(bool inserted)
    {
        Require(Sword is not null, InputActions.SwordHold);
        Sword.MoveTo(inserted ? Sword.MaximumDepth : 0);
        Report(InputActions.SwordHold, inserted);
    }

    /// <summary>Selects an accessory choice on the board's selector pins.</summary>
    public void SelectAccessory(int index)
    {
        SelectorProfile? profile = _controls.Selector;
        Require(profile is not null && index >= 0 && index < profile.Choices.Length, InputActions.SelectorSelect);
        if (index != SelectedAccessory && profile.Encoder is not null)
        {
            Debug.Assert(Rotary is not null);
            Rotary.Reset(Accessories);
        }
        int value = profile.Choices[index].Value;
        for (int bit = 0; bit < profile.Pins.Length; bit++)
        {
            InputSignal pin = profile.Pins[bit];
            bool active = (value & (1 << bit)) != 0;
            Accessories.SetInputDefault(pin.Port![0] - 'A', pin.Bit!.Value, pin.ActiveLow!.Value ? !active : active);
        }
        SelectedAccessory = index;
        Applied?.Invoke(new InputCommand(InputActions.SelectorSelect, index));
    }

    /// <summary>
    /// Presses or releases a <see cref="HandheldControls"/> input slot, the
    /// action <see cref="HandheldControls.SlotAction"/> names.
    /// </summary>
    /// <exception cref="ArgumentException">The board does not wire the slot.</exception>
    public void SetSlot(int slot, bool down)
    {
        string action = _controls.SlotAction(slot)
            ?? throw new ArgumentException($"Input slot {slot} is not wired on {_controls.Id}.");
        Apply(new InputCommand(action, down ? 1 : 0));
    }

    /// <summary>Releases held inputs and cancels motion, holding a sword at its current depth.</summary>
    public void Release()
    {
        Array.Clear(_directions);
        _controls.Release(_pins);
        if (_accessories is { } accessories)
        {
            accessories.MicrophoneSample = 0;
        }
        Touch?.Release(Accessories);
        StopBarcode();
        StopMovement();
        Motion?.Stop();
        Sword?.Stop();
        Rotary?.Stop();
        Applied?.Invoke(new InputCommand(InputActions.Release));
    }

    /// <summary>
    /// Returns the host-side models that checkpoints do not hold to their
    /// neutral state: the sword withdrawn, motion still and the encoder
    /// stopped. Recordings start here, as a replay's fresh models do.
    /// </summary>
    public void ResetHostModels()
    {
        Sword?.Reset(Accessories);
        Touch?.Release(Accessories);
        StopBarcode();
        StopMovement();
        Motion?.Stop();
        Rotary?.Reset(Accessories);
    }

    /// <summary>
    /// The actions that recreate the current accessory setup on fresh models:
    /// the selector choice and the sword identity. A recording stores them first.
    /// </summary>
    public IEnumerable<InputCommand> SetupCommands()
    {
        if (_controls.Rotary is not null)
        {
            Debug.Assert(Rotary is not null);
            yield return new InputCommand(InputActions.RotarySpeed, Rotary.TransitionsPerSecond);
        }
        if (SelectedAccessory >= 0)
        {
            yield return new InputCommand(InputActions.SelectorSelect, SelectedAccessory);
        }
        if (Sword is not null)
        {
            yield return new InputCommand(InputActions.SwordSelect, Sword.Sword);
        }
    }

    /// <summary>Applies a stored action, validating it: held actions take 0 or 1.</summary>
    /// <exception cref="ArgumentException">The action is unknown, invalid, or unsupported on this board.</exception>
    public void Apply(InputCommand command)
    {
        string action = command.Action;
        int value = command.Value;
        if (InputActions.IsHeld(action) && value is not (0 or 1))
        {
            throw new ArgumentException($"Held input '{action}' takes 0 or 1, not {value}.");
        }
        bool held = value == 1;
        if (action.StartsWith(InputActions.ButtonPrefix, StringComparison.Ordinal))
        {
            int button = _controls.ButtonIndex(action[InputActions.ButtonPrefix.Length..]);
            Require(button >= 0, action);
            SetButton(button, held);
            return;
        }
        if (action.StartsWith(InputActions.DirectionPrefix, StringComparison.Ordinal))
        {
            int direction = IndexOf(InputActions.Directions, action[InputActions.DirectionPrefix.Length..]);
            SetDirection(direction, held);
            return;
        }
        switch (action)
        {
            case InputActions.FingerContact:
                SetFingerContact(held);
                break;
            case InputActions.Microphone:
                SetMicrophone(held);
                break;
            case InputActions.MicrophoneLevel:
                Require(value is >= short.MinValue and <= short.MaxValue, action);
                SetMicrophoneLevel((short)value);
                break;
            case InputActions.MotionShake:
            case InputActions.MotionThrow:
                Require(value == 1, action);
                Gesture(action == InputActions.MotionThrow);
                break;
            case InputActions.RotaryDirection:
                SetRotaryDirection(value);
                break;
            case InputActions.RotarySpeed:
                SetRotarySpeed(value);
                break;
            case InputActions.RotaryTurn:
                TurnRotary(value);
                break;
            case InputActions.SwordSelect:
                Require(TrySelectSword(value), action);
                break;
            case InputActions.SwordDepth:
                Require(Sword is not null && value >= 0 && value <= Sword.MaximumDepth, action);
                MoveSword(value);
                break;
            case InputActions.SwordHold:
                HoldSword(held);
                break;
            case InputActions.SelectorSelect:
                SelectAccessory(value);
                break;
            case InputActions.MotionActivity:
                SetMotionActivity(value);
                break;
            case InputActions.MotionHold:
                SetMotionHold(held);
                break;
            case InputActions.TouchRegion:
                SetTouchRegion(value);
                break;
            case InputActions.BarcodeSwipe:
                Require(TrySwipeBarcode(value), action);
                break;
            case InputActions.Release:
                Require(value == 1, action);
                Release();
                break;
            default:
                throw new ArgumentException($"Unknown device action '{action}'.");
        }
    }

    /// <summary>Applies an action a player asked for; false, changing nothing, when the board cannot take it now.</summary>
    public bool TryApply(InputCommand command)
    {
        try
        {
            Apply(command);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private void Sample(ulong cycles)
    {
        if (Barcode is not null && _timed is not null)
        {
            Barcode.Sample(_pins, _timed.CyclesPerSecond, cycles);
            if (!Barcode.Moving)
            {
                UpdateSampling();
            }
        }
        if (_accessories is not { } machine)
        {
            return;
        }
        Sword?.Sample(machine, cycles);
        Motion?.Sample(machine, cycles);
        Rotary?.Sample(machine, cycles);
        Movement?.Sample(machine, cycles);
        Touch?.Sample(machine, cycles);
    }

    private void Report(string action, bool down)
    {
        Applied?.Invoke(new InputCommand(action, down ? 1 : 0));
    }

    private static int IndexOf(IReadOnlyList<string> names, string name)
    {
        for (int index = 0; index < names.Count; index++)
        {
            if (names[index] == name)
            {
                return index;
            }
        }
        return -1;
    }

    private void Require([DoesNotReturnIf(false)] bool condition, string action)
    {
        if (!condition)
        {
            throw new ArgumentException($"Invalid or unsupported action '{action}' for {_controls.Id}.");
        }
    }
}
