// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices;

/// <summary>Device wiring loaded from JSON; the core receives generic hardware inputs.</summary>
public sealed class HandheldControls
{
    private static readonly string[] DirectionNames = ["left", "right", "up", "down"];
    private readonly string[] _buttonIds;
    private readonly InputSignal[][] _powerKeyInputs;
    private readonly string? _importId;

    /// <summary>The chip the board is built around.</summary>
    public ChipFamily Family { get; }

    /// <summary>The storage the board's cartridge uses.</summary>
    public CartridgeFormat Cartridge => Definition.Cartridge ?? CartridgeFormat.Spi;

    /// <summary>Whether a cartridge with this boot header fits the board: same chip and storage.</summary>
    public bool Takes(CartridgeHeader header)
    {
        return header == new CartridgeHeader(Family, Cartridge);
    }

    /// <summary>Whether a running machine can take the other board's controls: same chip, cartridge type, storage wiring and circuits.</summary>
    public bool CanSwitchTo(HandheldControls other)
    {
        // A GPL951xx machine takes another display while it runs; a GPL162xx board's LCD is wired to its bus.
        return Family == other.Family && Cartridge == other.Cartridge && Definition.HasCircuitsOf(other.Definition)
            && (Family == ChipFamily.Gpl951xx || Definition.Display.ExternalLcd == other.Definition.Display.ExternalLcd);
    }

    /// <summary>The validated profile describing the board's wiring.</summary>
    public DeviceProfile Definition { get; }

    /// <summary>Case-insensitive profile identifier used for manual selection.</summary>
    public string Id => _importId ?? Definition.Id;

    /// <summary>Whether the player imported the profile. Its ID then differs from the one in its file.</summary>
    public bool Imported => _importId is not null;

    /// <summary>Display name of the profile.</summary>
    public string Name => Definition.Name;

    /// <summary>Number of primary buttons wired by the profile, one to four.</summary>
    public int ButtonCount => _buttonIds.Length;

    /// <summary>The board's special control besides its buttons.</summary>
    public ControlKind Kind { get; }

    /// <summary>The finger joystick, or null.</summary>
    public FingerProfile? Finger => Definition.Finger;

    /// <summary>The spring-return lever, or null.</summary>
    public LeverProfile? Lever => Definition.Lever;

    /// <summary>The mat the player stands on, or null.</summary>
    public FootMatProfile? FootMat => Definition.FootMat;

    /// <summary>The straw, or null.</summary>
    public StrawProfile? Straw => Definition.Straw;

    /// <summary>The rotating handle, or null.</summary>
    public RotaryProfile? Rotary => Definition.Rotary;

    /// <summary>The motion sensor, or null.</summary>
    public MotionProfile? Motion => Definition.Motion;

    /// <summary>Whether the whole device is moved in the hand, thrown and jumped with; one that is leaned or has a finger inside is not.</summary>
    public bool HandMoved => Definition is { Motion: not null, Flip: null, Lean: null };

    /// <summary>Whether the directions lean the device.</summary>
    public bool Leaned => Definition.Lean is { AimButton: null };

    /// <summary>Whether the device is a sword, which is swung and spun; its directions are buttons.</summary>
    public bool Swung => Definition.Lean is { AimButton: not null };

    /// <summary>Whether the device is a steering wheel, which left and right turn.</summary>
    public bool Steered => Definition.SteeringWheel || Definition.Lean?.WheelDegrees is not null;

    /// <summary>Whether the steering wheel can also be pulled towards the player, which its motion sensor feels.</summary>
    public bool WheelPulls => Steered && Motion is not null;

    /// <summary>The gear lever, or null.</summary>
    public GearLeverProfile? GearLever => Definition.GearLever;

    /// <summary>The notch the gear lever stands at when the device starts.</summary>
    public int StartGear => GearLever?.Start ?? 0;

    /// <summary>Whether the device can be kept moving, shaken or spun, while an input is held.</summary>
    public bool HoldsMotion => MotionContact is not null || Swung;

    /// <summary>Whether moving the player's own phone can move the device.</summary>
    public bool MovesWithPhone => Motion is not null || MotionContact is not null;

    /// <summary>Whether the device can be turned upside down.</summary>
    public bool TurnsOver => Flip is not null || (Leaned && !Steered);

    /// <summary>What turning the device upside down changes, or null when nothing does.</summary>
    public FlipProfile? Flip => Definition.Flip;

    /// <summary>The sword accessory, or null.</summary>
    public SwordProfile? Sword => Definition.Sword;

    /// <summary>The accessory selector, or null.</summary>
    public SelectorProfile? Selector => Definition.Selector;

    /// <summary>The selector when it is a switch with two positions, such as a lid, or null.</summary>
    public SelectorProfile? Toggle => Selector is { Encoder: null, Choices.Length: 2 } ? Selector : null;

    /// <summary>Whether pressing a button slot puts the <see cref="Toggle"/> back to its first position, as a catch springs a lid open.</summary>
    public bool ReleasesToggle(int button)
    {
        return Toggle?.ReleasedBy is { } id && ButtonIndex(id) == button;
    }

    /// <summary>The touch screen, or null.</summary>
    public TouchScreenProfile? TouchScreen => Definition.TouchScreen;

    /// <summary>The microphone, or null.</summary>
    public MicrophoneProfile? Microphone => Definition.Microphone;

    /// <summary>The movement contact, or null.</summary>
    public MotionContactProfile? MotionContact => Definition.MotionContact;

    /// <summary>The sound link to another device, or null.</summary>
    public LinkProfile? Link => Definition.Link;

    /// <summary>The removable card slot, or null.</summary>
    public CardSlotProfile? CardSlot => Definition.CardSlot;

    /// <summary>The barcode reader for swiped cards, or null.</summary>
    public BarcodeReaderProfile? BarcodeReader => Definition.BarcodeReader;

    /// <summary>The device's NFC reader and its cards, or null without one.</summary>
    public NfcReaderProfile? NfcReader => Definition.NfcReader;

    /// <summary>Whether the directional inputs drive anything: a joystick, finger, lever, straw, motion, a foot mat, a handle or an encoder.</summary>
    public bool HasDirections => Kind is ControlKind.Joystick or ControlKind.Finger or ControlKind.Lever or ControlKind.Straw
        or ControlKind.Motion or ControlKind.Rotary or ControlKind.FootMat;

    /// <summary>Whether only left and right act: a lever, a rotating handle or a steering wheel.</summary>
    public bool HorizontalOnly => Kind is ControlKind.Lever or ControlKind.Rotary || Steered
        || (Kind == ControlKind.Joystick && !Definition.Directions.ContainsKey("up"));

    /// <summary>Whether only up and down drive anything: a joystick wired as an up/down rocker.</summary>
    public bool VerticalOnly => Kind == ControlKind.Joystick && !Definition.Directions.ContainsKey("left");

    /// <summary>Whether a direction (0 left, 1 right, 2 up, 3 down) drives anything on this board.</summary>
    public bool HasDirection(int direction)
    {
        return HasDirections && direction is >= 0 and < 4
            && !(HorizontalOnly && direction >= 2) && !(VerticalOnly && direction < 2)
            && !(Kind == ControlKind.Straw && direction == 2);
    }

    /// <summary>Wraps a profile, ordering its buttons by ordinal ID to fix their numeric slots.</summary>
    /// <param name="definition">The profile describing the board's wiring.</param>
    /// <param name="family">The chip the board is built around.</param>
    /// <param name="importId">The ID of an imported profile, set apart from those of installed ones.</param>
    public HandheldControls(DeviceProfile definition, ChipFamily family, string? importId = null)
    {
        _importId = importId;
        Family = family;
        Definition = definition;
        _buttonIds = definition.Buttons.Keys.Order(StringComparer.Ordinal).ToArray();
        _powerKeyInputs = [.. definition.PowerKeyInputs()];
        Kind = definition switch
        {
            { TouchScreen: not null } => ControlKind.TouchScreen,
            { TrainLevers: not null } => ControlKind.TrainLevers,
            { FootMat: not null } => ControlKind.FootMat,
            { Lever: not null } => ControlKind.Lever,
            { Straw: not null } => ControlKind.Straw,
            { Finger: not null } => ControlKind.Finger,
            { Sword: not null } => ControlKind.Sword,
            { Lean.AimButton: not null } => ControlKind.Joystick,
            { Motion: not null } => ControlKind.Motion,
            { Rotary: not null } => ControlKind.Rotary,
            { Directions.Count: > 0 } => ControlKind.Joystick,
            { Selector: not null } => ControlKind.Selector,
            _ => ControlKind.Buttons
        };
    }

    /// <summary>
    /// The action an input slot drives on this board, or null when it wires
    /// none: slots 0 to 3 are buttons, with slot 3 the sword hold or finger
    /// contact on such boards; 4 to 7 are directions; 8 is the microphone and
    /// 9 the movement contact.
    /// </summary>
    public string? SlotAction(int slot)
    {
        return slot switch
        {
            3 when Kind == ControlKind.Sword => InputActions.SwordHold,
            3 when Kind == ControlKind.Finger => InputActions.FingerContact,
            >= 0 and < 4 when slot < ButtonCount => InputActions.Button(ButtonId(slot)),
            >= 4 and <= 7 when HasDirection(slot - 4) => InputActions.Direction(slot - 4),
            8 when Microphone is not null => InputActions.Microphone,
            9 when HoldsMotion => InputActions.MotionHold,
            _ => null
        };
    }

    /// <summary>Returns the profile button ID in a numeric button slot.</summary>
    /// <param name="index">Button slot, below <see cref="ButtonCount"/>.</param>
    /// <returns>The case-sensitive button ID.</returns>
    public string ButtonId(int index)
    {
        return _buttonIds[index];
    }

    /// <summary>Returns the numeric slot of a profile button ID.</summary>
    /// <param name="id">Case-sensitive button ID.</param>
    /// <returns>The button slot, or -1 when the profile has no such button.</returns>
    public int ButtonIndex(string id)
    {
        return Array.IndexOf(_buttonIds, id);
    }

    /// <summary>Returns the display label of a button slot, defaulting to its ID.</summary>
    /// <param name="index">Button slot, below <see cref="ButtonCount"/>.</param>
    /// <returns>The configured label or the button ID.</returns>
    public string ButtonLabel(int index)
    {
        string id = _buttonIds[index];
        return Definition.Labels.GetValueOrDefault(id, id);
    }

    /// <summary>The caption of a direction (0 left, 1 right, 2 up, 3 down), such as Previous on a rocker; defaults to its name.</summary>
    public string DirectionLabel(int direction)
    {
        string name = DirectionNames[direction];
        return Definition.Labels.GetValueOrDefault(name, char.ToUpperInvariant(name[0]) + name[1..]);
    }

    /// <summary>The physical marking to show on a button, or its logical ID.</summary>
    public string ButtonSymbol(int index)
    {
        string id = ButtonId(index);
        return Definition.Symbols.GetValueOrDefault(id, id);
    }

    /// <summary>
    /// Presses or releases an input slot by driving its configured GPIO signals.
    /// </summary>
    /// <remarks>
    /// Slots 0 to 3 are primary buttons, with slot 3 being the finger contact on finger
    /// boards; slots 4 to 7 are the left, right, up and down directions.
    /// </remarks>
    /// <param name="machine">The emulated SoC whose input ports are driven.</param>
    /// <param name="button">Input slot, 0 to 7; slots without wiring are ignored.</param>
    /// <param name="down">True to press, false to release.</param>
    public void SetButton(IInputPins machine, int button, bool down)
    {
        if (button >= 4 && button < 8)
        {
            SetDirection(machine, button - 4, down);
            return;
        }
        if (Finger is { } finger && button == 3)
        {
            Apply(machine, finger.Contact, down);
            return;
        }
        if (button >= 0 && button < _buttonIds.Length)
        {
            Apply(machine, Definition.Buttons[_buttonIds[button]], down);
        }
    }

    /// <summary>
    /// Presses or releases a joystick or finger direction, or a steering wheel's button for it; ignored
    /// on boards whose directions only drive the motion sensor or rotary encoder.
    /// </summary>
    /// <param name="machine">The emulated SoC whose input ports are driven.</param>
    /// <param name="direction">0 left, 1 right, 2 up, 3 down.</param>
    /// <param name="down">True to press, false to release.</param>
    public void SetDirection(IInputPins machine, int direction, bool down)
    {
        if (direction is < 0 or >= 4)
        {
            return;
        }
        switch (Kind)
        {
            case ControlKind.Lever when Lever is { } lever:
                if (direction < 2)
                {
                    Apply(machine, direction == 0 ? lever.Left : lever.Right, down);
                }
                break;
            case ControlKind.Straw when Straw is { } straw:
                if (direction != 2)
                {
                    Apply(machine, direction switch { 0 => straw.Left, 1 => straw.Right, _ => straw.Push }, down);
                }
                break;
            case ControlKind.Finger when Finger is { } finger:
                Apply(machine, finger.Directions[DirectionNames[direction]], down);
                break;
            case ControlKind.Joystick or ControlKind.Motion when Definition.Directions.TryGetValue(DirectionNames[direction], out InputSignal[]? signals):
                Apply(machine, signals, down);
                break;
        }
    }

    /// <summary>
    /// Applies the board configuration to the SoC: display type (and an external LCD's size), display
    /// sync pin, SPI flash identity, motion sensor wiring and idle GPIO input levels.
    /// </summary>
    /// <param name="machine">The emulated SoC to configure.</param>
    public void ConfigureHardware(IInputPins machine)
    {
        if (machine is IMachine board)
        {
            board.BoardIdentity = Definition.HardwareIdentity;
        }
        var gpl951 = machine as Gpl951xx;
        if (gpl951 is not null)
        {
            ConfigureGpl951(gpl951);
        }
        Array.Fill(machine.Buttons, ushort.MaxValue);
        foreach ((string port, ushort value) in Definition.PortDefaults)
        {
            machine.Buttons[port[0] - 'A'] = value;
        }
        if (Definition.TrainLevers is { } levers)
        {
            Apply(machine, levers.Brake, false);
            Apply(machine, levers.Power, false);
        }
        foreach (GearNotchProfile notch in GearLever?.Notches ?? [])
        {
            Apply(machine, notch.Signals, false);
        }
        Release(machine);
        gpl951?.SetInputDefaults(machine.Buttons);
    }

    private void ConfigureGpl951(Gpl951xx machine)
    {
        if (NfcReader is { } reader)
        {
            machine.ConfigureNfcReader(reader.ChipSelect.Port![0] - 'A', reader.ChipSelect.Bit ?? 0);
        }
        else
        {
            machine.DisconnectNfcReader();
            InputSignal? select = Definition.CardSlot?.ChipSelect;
            machine.ConfigureRemovableFlash(select is null ? -1 : select.Port![0] - 'A', select?.Bit ?? 0, select?.ActiveLow ?? true);
        }
        // Only an external LCD has a board-defined size; the internal display's size belongs
        // to the game and to checkpoints, so configuring the board again keeps it.
        if (Definition.Display is { ExternalLcd: true, Width: { } width, Height: { } height })
        {
            machine.ConfigureDisplay(width, height, externalLcd: true, Definition.Display.LcdBusWidth);
        }
        else
        {
            machine.UseInternalDisplay();
        }
        machine.DisplayRotation = Definition.Display.Rotation;
        InputSignal? sync = Definition.Display.SyncPin;
        machine.ConfigureDisplaySync(sync is null ? -1 : sync.Port![0] - 'A', sync?.Bit ?? 0, sync?.ActiveLow ?? false);
        machine.Bus.Flash.ManufacturerId = Definition.Flash.ManufacturerId;
        machine.Bus.Flash.MemoryType = Definition.Flash.MemoryType;
        if (Definition.Motion is { } motion)
        {
            machine.ConfigureMotionSensor(motion.GetWiring());
        }
        else
        {
            machine.DisconnectMotionSensor();
        }
    }

    /// <summary>Releases every primary button and direction, restoring their idle signal levels.</summary>
    /// <param name="machine">The emulated SoC whose input ports are driven.</param>
    public void Release(IInputPins machine)
    {
        if (Definition.MotionContact is { } contact)
        {
            Apply(machine, contact.Signals, false);
        }
        if (Definition.Flip is { } flip)
        {
            Apply(machine, flip.Contact, false);
            Apply(machine, flip.Press, false);
        }
        if (machine is IAccessoryMachine accessories)
        {
            accessories.CapacitiveTouchMask = 0;
        }
        if (Definition.Microphone is { } microphone)
        {
            Apply(machine, microphone.Signals, false);
        }
        for (int button = 0; button < 4; button++)
        {
            SetButton(machine, button, false);
            SetDirection(machine, button, false);
        }
    }

    /// <summary>The button at a place on the device: turned over, the two side buttons have changed places.</summary>
    /// <param name="index">Button index with the device the right way up.</param>
    /// <param name="flipped">Whether the device is upside down.</param>
    public int ButtonAt(int index, bool flipped)
    {
        if (!flipped || (Flip?.Swap ?? Definition.Lean?.Swap) is not [{ } one, { } other])
        {
            return index;
        }
        int first = ButtonIndex(one);
        int second = ButtonIndex(other);
        return index == first ? second : index == second ? first : index;
    }

    private void Apply(IInputPins machine, InputSignal[] signals, bool down)
    {
        foreach (InputSignal signal in signals)
        {
            if (signal.Type == "powerKey" && !down && AnotherInputHoldsPowerKey(machine, signals))
            {
                continue;
            }
            signal.Apply(machine, down);
        }
    }

    // Inputs that share the power key each drive a pin too, which shows whether they are held.
    private bool AnotherInputHoldsPowerKey(IInputPins machine, InputSignal[] released)
    {
        foreach (InputSignal[] signals in _powerKeyInputs)
        {
            if (signals != released && signals.Any(signal => signal.IsAsserted(machine)))
            {
                return true;
            }
        }
        return false;
    }
}
