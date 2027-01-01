// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics.CodeAnalysis;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices;

/// <summary>
/// The device actions of a board, shared by interactive hosts and
/// headless replays: buttons, directions and the accessories (finger pad,
/// microphone, motion sensor, rotary encoder, sword and selector).
/// </summary>
/// <remarks>
/// Hosts call the typed methods; scenarios store the same actions as
/// <see cref="InputCommand"/>s, which <see cref="Apply"/> turns back into those
/// calls. Actions a board does not support fail explicitly.
/// </remarks>
public sealed partial class DeviceInputs
{
    private readonly IInputPins _pins;
    private readonly IAccessoryMachine? _accessories;
    private readonly IMotionMachine? _motionBoard;
    private readonly ITimedInputMachine? _timed;
    private IAccessoryMachine Accessories => _accessories
        ?? throw new NotSupportedException("This chip does not support timed accessories.");
    private IMotionMachine MotionBoard => _motionBoard
        ?? throw new NotSupportedException("This chip does not support motion sensors.");
    private readonly HandheldControls _controls;
    private readonly Action<ulong> _sample;
    private readonly bool[] _directions = new bool[4];
    private int _motionActivity;
    private bool _motionHeld;

    /// <summary>Connects the profile's timed input models to an already configured machine.</summary>
    public DeviceInputs(IInputPins machine, HandheldControls controls)
    {
        _pins = machine;
        _accessories = machine as IAccessoryMachine;
        _motionBoard = machine as IMotionMachine;
        _timed = machine as ITimedInputMachine;
        _controls = controls;
        _sample = Sample;
        Sword = controls.Sword is { } sword ? new SwordInput(sword) : null;
        HardButton = controls.Flip is { } flip ? new HardButtonInput(flip) : null;
        Motion = controls.Motion is not null ? new MotionInput(upright: controls.Flip is not null, controls.Definition.Lean) : null;
        Movement = controls.MotionContact is { } contact ? new MotionContactInput(contact) : null;
        Straw = controls.Straw is { } straw ? new StrawInput(straw) : null;
        Touch = controls.TouchScreen is { } touch ? new TouchInput(touch) : null;
        Barcode = controls.BarcodeReader is { } reader ? new BarcodeInput(reader) : null;
        Wireless = controls.Definition.WirelessHandle is { } handle ? new WirelessInput(handle) : null;
        FootMat = controls.FootMat is { } mat ? new FootMatInput(mat) : null;
        FootMat?.Stand(machine);
        Nfc = controls.NfcReader is { } slot && machine is Gpl951xx board ? new NfcInput(slot, board) : null;
        RotaryProfile? rotary = controls.Rotary ?? controls.Selector?.Encoder;
        Rotary = rotary is not null ? new RotaryInput(rotary) : null;
        // A restored machine may hold the contacts at another phase than the model's.
        Rotary?.Reset(Accessories);
        Sword?.Reset(Accessories);
        if (controls.Selector is not null)
        {
            SelectAccessory(0);
        }
        UpdateSampling();
    }

    // Ticks that may change an input interrupt compiled execution and skipped waits, so the
    // callback stays only while a model uses it, and the machine knows how long it rests.
    private void UpdateSampling()
    {
        if (_timed is null)
        {
            return;
        }
        bool needed = _scheduled.Count != 0 || Sword is not null || Motion is { Moving: true } || HardButton is { Inside: true } || Straw is { Moving: true } || Rotary is { Moving: true } || AccessoryMoving || Touch is not null
            || Movement is not null || Barcode is { Moving: true } || Wireless is { Moving: true } || FootMat is { Moving: true } || Nfc is { Moving: true };
        Action<ulong>? sample = needed ? _sample : null;
        if (_timed.SampleInputs != sample)
        {
            _timed.SampleInputs = sample;
        }
        ulong rest = needed ? NextChange() : 0;
        if (_timed.InputsRestUntil != rest)
        {
            _timed.InputsRestUntil = rest;
        }
    }

    /// <summary>Machine time before which no model changes anything the machine can observe.</summary>
    private ulong NextChange()
    {
        if (Motion is { Moving: true })
        {
            // A moving sensor reads differently at every tick.
            return 0;
        }
        ulong next = Math.Min(Sword?.NextChange ?? ulong.MaxValue, HardButton?.NextChange ?? ulong.MaxValue);
        next = Math.Min(next, Math.Min(Straw?.NextChange ?? ulong.MaxValue, Touch?.NextChange ?? ulong.MaxValue));
        next = Math.Min(next, Math.Min(Movement?.NextChange ?? ulong.MaxValue, Barcode?.NextChange ?? ulong.MaxValue));
        next = Math.Min(next, Math.Min(Wireless?.NextChange ?? ulong.MaxValue, FootMat?.NextChange ?? ulong.MaxValue));
        next = Math.Min(next, Nfc?.NextChange ?? ulong.MaxValue);
        if (_scheduled.TryPeek(out (int Slot, bool Down, ulong Time) change))
        {
            next = Math.Min(next, change.Time);
        }
        if (Rotary is { Moving: true } || AccessoryMoving)
        {
            next = Math.Min(next, NextAccessoryChange());
        }
        return next;
    }

    /// <summary>The barcode reader's card slot, or null.</summary>
    public BarcodeInput? Barcode { get; }

    /// <summary>Whether the device has a barcode reader and the game has it switched on.</summary>
    public bool CardReaderOn => Barcode?.IsOn(_pins) ?? false;

    /// <summary>
    /// Swipes a numbered card through the barcode reader. Returns false, without
    /// an effect, while the previous card is still passing.
    /// </summary>
    public bool TrySwipeBarcode(int number)
    {
        Require(Barcode is not null && _controls.BarcodeReader?.HasCard(number) == true, InputActions.BarcodeSwipe);
        if (Barcode.Moving)
        {
            return false;
        }
        Barcode.Swipe(number);
        UpdateSampling();
        return true;
    }

    /// <summary>The NFC reader's slot, or null.</summary>
    public NfcInput? Nfc { get; }

    /// <summary>Slashes a card past the NFC reader; false while another card is in the slot.</summary>
    /// <param name="number">The card's number in the profile.</param>
    public bool TrySlashCard(int number)
    {
        Require(Nfc is not null && _controls.NfcReader?.Card(number) is not null, InputActions.NfcSlash);
        if (Nfc.Moving)
        {
            return false;
        }
        Nfc.Slash(number);
        UpdateSampling();
        return true;
    }

    private void StopCard()
    {
        if (Nfc is { Moving: true })
        {
            Nfc.Stop();
            UpdateSampling();
        }
    }

    private void StopBarcode()
    {
        if (Barcode is { Moving: true })
        {
            Barcode.Stop(_pins);
            UpdateSampling();
        }
    }

    /// <summary>The wireless handle's transmitter, or null.</summary>
    public WirelessInput? Wireless { get; }

    /// <summary>The player on the board's foot mat, or null.</summary>
    public FootMatInput? FootMat { get; }

    private void MoveFeet(int direction, bool pressed)
    {
        Require(FootMat is not null, $"direction {direction}");
        if (direction >= 2)
        {
            FootMat.Walk(running: _directions[2], walking: _directions[3]);
        }
        else if (pressed)
        {
            FootMat.Jump(direction == 0 ? FootMatMove.HopLeft : FootMatMove.HopRight);
        }
        UpdateSampling();
    }

    /// <summary>Active movement-contact detector, when present.</summary>
    public MotionContactInput? Movement { get; }

    /// <summary>Measured host movement, zero to 1000.</summary>
    public void SetMotionActivity(int activity)
    {
        Require(Movement is not null && activity is >= 0 and <= 1000, InputActions.MotionActivity);
        _motionActivity = activity;
        Movement.SetActivity(Accessories, _motionHeld ? 1000 : activity);
        UpdateSampling();
    }

    /// <summary>Hold to move continuously, or to spin a sword; releasing retains any physical sensor movement.</summary>
    public void SetMotionHold(bool held)
    {
        if (Motion is not null && _controls.Swung)
        {
            Motion.Spin(held, MotionBoard);
            UpdateSampling();
            return;
        }
        Require(Movement is not null, InputActions.MotionHold);
        _motionHeld = held;
        Movement.SetActivity(Accessories, held ? 1000 : _motionActivity);
        UpdateSampling();
    }

    private void StopMovement()
    {
        _motionHeld = false;
        _motionActivity = 0;
        Movement?.Stop(Accessories);
    }

    /// <summary>Active sword encoder, when present.</summary>
    public SwordInput? Sword { get; }

    /// <summary>The straw's sideways swing, when the board has a straw.</summary>
    public StrawInput? Straw { get; }

    /// <summary>Active capacitive screen contact model, when present.</summary>
    public TouchInput? Touch { get; }

    /// <summary>Touch region 1–4 in screen order, or zero to release.</summary>
    public void SetTouchRegion(int region)
    {
        Require(Touch is not null && region is >= 0 and <= 4, InputActions.TouchRegion);
        Touch.SetRegion(Accessories, region);
        UpdateSampling();
    }

    /// <summary>Active quadrature encoder for a crank or sliding accessory, when present.</summary>
    public RotaryInput? Rotary { get; }

    /// <summary>Presses or releases a profile button by slot, below <see cref="HandheldControls.ButtonCount"/>.</summary>
    public void SetButton(int button, bool down)
    {
        Require(button >= 0 && button < _controls.ButtonCount, $"button slot {button}");
        _controls.SetButton(_pins, _controls.ButtonAt(button, Flipped), down);
        if (Wireless is not null)
        {
            Wireless.Press(_controls.Definition.Buttons[_controls.ButtonId(button)], down);
            UpdateSampling();
        }
        if (_controls.Definition.Lean?.AimButton == _controls.ButtonId(button))
        {
            _aiming = down;
            UpdateAim();
        }
        if (down && SelectedAccessory > 0 && _controls.ReleasesToggle(button))
        {
            SelectAccessory(0);
        }
    }

    /// <summary>Presses or releases a direction: 0 left, 1 right, 2 up, 3 down.</summary>
    /// <remarks>On motion and rotary boards the directions drive those models instead of GPIO contacts.</remarks>
    public void SetDirection(int direction, bool down)
    {
        Require(direction is >= 0 and < 4 && _controls.HasDirections, $"direction {direction}");
        bool pressed = down && !_directions[direction];
        _directions[direction] = down;
        if (_controls.Lever is not null)
        {
            _controls.SetDirection(_pins, 0, _directions[0] && !_directions[1]);
            _controls.SetDirection(_pins, 1, _directions[1] && !_directions[0]);
        }
        else if (Straw is not null && direction < 2)
        {
            Straw.Lean(Accessories, direction, down);
            UpdateSampling();
        }
        else if (FootMat is not null)
        {
            MoveFeet(direction, pressed);
        }
        else if (_controls.Steered)
        {
            UpdateWheelButtons();
        }
        else if (!UpsideDown)
        {
            _controls.SetDirection(_pins, direction, down);
        }
        if (Wireless is not null && _controls.Definition.Directions.TryGetValue(InputActions.Directions[direction], out InputSignal[]? signals))
        {
            Wireless.Press(signals, down);
            UpdateSampling();
        }
        if (Motion is not null)
        {
            Motion.SetDirection(direction, down, MotionBoard);
            UpdateAim();
            UpdateSampling();
        }
        if (Rotary is not null)
        {
            if (_controls.Rotary is { } rotary)
            {
                Rotary.SetSpeed(rotary.TransitionsPerSecond, Accessories);
            }
            Rotary.Direction = (_directions[1] ? 1 : 0) - (_directions[0] ? 1 : 0);
            UpdateSampling();
        }
    }

    /// <summary>Touches or lifts the finger pad's contact.</summary>
    public void SetFingerContact(bool down)
    {
        Require(_controls.Finger is not null, InputActions.FingerContact);
        if (UpsideDown)
        {
            HardButton?.Hold(Accessories, down);
            UpdateSampling();
        }
        else
        {
            _controls.SetButton(_pins, 3, down);
        }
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
    }

    /// <summary>Turns the rotary encoder: -1 one way, 1 the other, 0 to stop.</summary>
    public void SetRotaryDirection(int direction)
    {
        Require(_controls.Rotary is not null && Rotary is not null && direction is >= -1 and <= 1, InputActions.RotaryDirection);
        Rotary.Direction = direction;
        UpdateSampling();
    }

    /// <summary>Sets a rotating handle's speed in contact transitions per emulated second.</summary>
    public void SetRotarySpeed(int transitionsPerSecond)
    {
        Require(_controls.Rotary is not null && Rotary is not null
            && transitionsPerSecond is >= 1 and <= 48000, InputActions.RotarySpeed);
        Rotary.SetSpeed(transitionsPerSecond, Accessories);
        UpdateSampling();
    }

    /// <summary>Moves the handle by a finite number of encoder edges.</summary>
    public void TurnRotary(int steps)
    {
        Require(_controls.Rotary is not null && Rotary is not null && steps is >= -48000 and <= 48000, InputActions.RotaryTurn);
        Rotary.TurnBy(steps);
        UpdateSampling();
    }

    /// <summary>Clicks the handle round by whole detents, clockwise positive, at the board's own contact speed.</summary>
    public void TurnHandle(int detents)
    {
        RotaryProfile? handle = _controls.Rotary;
        Require(handle is not null && Rotary is not null && detents is >= -1000 and <= 1000, "handle turn");
        Rotary.SetSpeed(handle.TransitionsPerSecond, Accessories);
        Rotary.TurnBy(detents * handle.TransitionsPerDetent);
        UpdateSampling();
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
        UpdateSampling();
        return true;
    }

    /// <summary>Moves the sword towards a depth, clamped to 0 through its maximum; 0 withdraws it.</summary>
    public void MoveSword(int depth)
    {
        Require(Sword is not null, InputActions.SwordDepth);
        int target = Math.Clamp(depth, 0, Sword.MaximumDepth);
        Sword.MoveTo(target);
        UpdateSampling();
    }

    /// <summary>Inserts the sword fully, or withdraws it.</summary>
    public void HoldSword(bool inserted)
    {
        Require(Sword is not null, InputActions.SwordHold);
        Sword.MoveTo(inserted ? Sword.MaximumDepth : 0);
        UpdateSampling();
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

    /// <summary>Moves one handle to a notch. Releasing a key or lifting a finger leaves it there.</summary>
    public void SetLever(string action, int notch)
    {
        TrainLeversProfile? levers = _controls.Definition.TrainLevers;
        Require(levers is not null && action is InputActions.Brake or InputActions.Power && notch is >= 0 and <= 2, action);
        InputSignal[] contacts = action == InputActions.Brake ? levers.Brake : levers.Power;
        contacts[0].Apply(_pins, notch == 1);
        contacts[1].Apply(_pins, notch == 2);
    }

    /// <summary>Moves the gear lever to a notch, where it stays.</summary>
    public void SetGear(int notch)
    {
        GearLeverProfile? lever = _controls.GearLever;
        Require(lever is not null && notch >= 0 && notch < lever.Notches.Length, InputActions.Gear);
        // The contact of the old notch opens before the one of the new notch closes.
        foreach (InputSignal signal in lever.Notches.SelectMany(place => place.Signals))
        {
            signal.Apply(_pins, false);
        }
        foreach (InputSignal signal in lever.Notches[notch].Signals)
        {
            signal.Apply(_pins, true);
        }
    }

    /// <summary>Releases held inputs and cancels motion, holding a sword at its current depth.</summary>
    public void Release()
    {
        _scheduled.Clear();
        Array.Clear(_directions);
        _wheelSide = 0;
        _aiming = false;
        _controls.Release(_pins);
        if (_accessories is { } accessories)
        {
            accessories.MicrophoneSample = 0;
        }
        Touch?.Release(Accessories);
        StopBarcode();
        StopCard();
        StopMovement();
        Wireless?.Release();
        FootMat?.Stand(_pins);
        HardButton?.Stop(_pins);
        Straw?.Release(_pins);
        Motion?.Stop();
        Sword?.Stop();
        Rotary?.Stop();
        UpdateSampling();
    }

    /// <summary>
    /// Returns the host-side models that checkpoints do not hold to their
    /// neutral state: the sword withdrawn, motion still and the encoder
    /// stopped.
    /// </summary>
    public void ResetHostModels()
    {
        _scheduled.Clear();
        if (_controls.Definition.TrainLevers is not null)
        {
            SetLever(InputActions.Brake, 0);
            SetLever(InputActions.Power, 0);
        }
        if (_controls.GearLever is not null)
        {
            SetGear(_controls.StartGear);
        }
        Sword?.Reset(Accessories);
        Touch?.Release(Accessories);
        StopBarcode();
        StopCard();
        StopMovement();
        Wireless?.Reset(_pins);
        FootMat?.Stand(_pins);
        HardButton?.Stop(_pins);
        Straw?.Release(_pins);
        Motion?.Reset();
        Rotary?.Reset(Accessories);
        _accessoryDepth = 0;
        _slotEmptyUntil = 0;
        UpdateSampling();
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
            case InputActions.MotionJump:
                Require(value == 1, action);
                Gesture(action switch
                {
                    InputActions.MotionThrow => MotionGesture.Throw,
                    InputActions.MotionJump => MotionGesture.Jump,
                    _ => MotionGesture.Shake
                });
                break;
            case InputActions.MatJump:
                Require(value == 1 && FootMat is not null, action);
                FootMat.Jump(FootMatMove.Jump);
                UpdateSampling();
                break;
            case InputActions.MatHome:
                Require(value == 1 && FootMat is not null, action);
                FootMat.PressHome(_pins);
                UpdateSampling();
                break;
            case InputActions.MotionSwing:
                Require(value is >= 0 and < 4, action);
                Gesture(MotionGesture.SwingLeft + value);
                break;
            case InputActions.MotionTilt:
                SetTilt(value);
                break;
            case InputActions.MotionPhone:
                Require(value is 0 or 1, action);
                SetPhone(held);
                break;
            case InputActions.MotionFlip:
                Flip(held);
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
            case InputActions.Brake:
            case InputActions.Power:
                SetLever(command.Action, value);
                break;
            case InputActions.Gear:
                SetGear(value);
                break;
            case InputActions.SelectorDepth:
                MoveAccessory(value);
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
            case InputActions.NfcSlash:
                Require(TrySlashCard(value), action);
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
        ApplyScheduled(cycles);
        if (Barcode is not null && _timed is not null)
        {
            Barcode.Sample(_pins, _timed.CyclesPerSecond, cycles);
        }
        if (_timed is not null)
        {
            Wireless?.Sample(_pins, _timed.CyclesPerSecond, cycles);
            FootMat?.Sample(_pins, _timed.CyclesPerSecond, cycles);
        }
        if (Nfc is { Moving: true })
        {
            Nfc.Sample(cycles);
        }
        if (Motion is { Moving: true })
        {
            Motion.Sample(MotionBoard, cycles);
        }
        if (_accessories is { } machine)
        {
            SampleAccessories(machine, cycles);
        }
        UpdateSampling();
    }

    private void SampleAccessories(IAccessoryMachine machine, ulong cycles)
    {
        Sword?.Sample(machine, cycles);
        if (HardButton is { Inside: true })
        {
            HardButton.Sample(machine, cycles);
        }
        if (Straw is { Moving: true })
        {
            Straw.Sample(machine, cycles);
        }
        if (Rotary is not null)
        {
            SampleAccessory(cycles);
            Rotary.Sample(machine, cycles);
        }
        Movement?.Sample(machine, cycles);
        Touch?.Sample(machine, cycles);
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
