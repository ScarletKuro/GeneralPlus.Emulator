// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Hardware;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices;

/// <summary>Device wiring loaded from JSON; the core receives generic hardware inputs.</summary>
public sealed class HandheldControls
{
    private static readonly string[] DirectionNames = ["left", "right", "up", "down"];
    private readonly string[] _buttonIds;

    /// <summary>The validated profile describing the board's wiring.</summary>
    public DeviceProfile Definition { get; }

    /// <summary>Case-insensitive profile identifier used for manual selection.</summary>
    public string Id => Definition.Id;

    /// <summary>Display name of the profile.</summary>
    public string Name => Definition.Name;

    /// <summary>Number of primary buttons wired by the profile, one to four.</summary>
    public int ButtonCount => _buttonIds.Length;

    /// <summary>Whether the board has a finger contact sensor, driven through button slot 3 and the directions.</summary>
    public bool HasFinger => Definition.Finger is not null;

    /// <summary>Whether the directional inputs drive anything: a joystick map, finger directions, motion or rotary.</summary>
    public bool HasDirections => HasLever || HasFinger || HasMotion || HasRotary || Definition.Selector?.Encoder is not null
        || Definition.Directions.Count != 0;

    /// <summary>Whether the board has a motion sensor on GPIO-driven I2C.</summary>
    public bool HasMotion => Definition.Motion is not null;

    /// <summary>Whether the board has a two-contact quadrature rotary encoder.</summary>
    public bool HasRotary => Definition.Rotary is not null;
    /// <summary>Whether left/right operate a spring-return lever.</summary>
    public bool HasLever => Definition.Lever is not null;

    /// <summary>Whether the board has an accessory selector reported through GPIO identity contacts.</summary>
    public bool HasSelector => Definition.Selector is not null;

    /// <summary>Whether the board has a sword accessory with identity contacts and an insertion encoder.</summary>
    public bool HasSword => Definition.Sword is not null;

    /// <summary>Whether the board has a microphone ADC or external sound-detector contacts.</summary>
    public bool HasMicrophone => Definition.Microphone is not null;
    /// <summary>Whether the board has movement-switch contacts.</summary>
    public bool HasMotionContact => Definition.MotionContact is not null;

    /// <summary>Whether the device can link with another through its speaker and microphone.</summary>
    public bool HasLink => Definition.Link is not null;

    /// <summary>Whether the display has four capacitive touch regions.</summary>
    public bool HasTouchScreen => Definition.TouchScreen is not null;

    /// <summary>Wraps a profile, ordering its buttons by ordinal ID to fix their numeric slots.</summary>
    /// <param name="definition">The profile describing the board's wiring.</param>
    public HandheldControls(DeviceProfile definition)
    {
        Definition = definition;
        _buttonIds = definition.Buttons.Keys.Order(StringComparer.Ordinal).ToArray();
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
    public void SetButton(Gpl951xx machine, int button, bool down)
    {
        if (button >= 4 && button < 8)
        {
            SetDirection(machine, button - 4, down);
            return;
        }
        if (Definition.Finger is { } finger && button == 3)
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
    /// Presses or releases a joystick or finger direction; ignored on boards whose
    /// directions drive the motion sensor or rotary encoder instead.
    /// </summary>
    /// <param name="machine">The emulated SoC whose input ports are driven.</param>
    /// <param name="direction">0 left, 1 right, 2 up, 3 down.</param>
    /// <param name="down">True to press, false to release.</param>
    public void SetDirection(Gpl951xx machine, int direction, bool down)
    {
        if (Definition.Lever is { } lever)
        {
            if (direction == 0)
            {
                Apply(machine, lever.Left, down);
            }
            else if (direction == 1)
            {
                Apply(machine, lever.Right, down);
            }
            return;
        }
        if (!HasMotion && !HasRotary && Definition.Selector?.Encoder is null
            && HasDirections && direction >= 0 && direction < DirectionNames.Length)
        {
            Dictionary<string, InputSignal[]> directions = Definition.Finger?.Directions ?? Definition.Directions;
            Apply(machine, directions[DirectionNames[direction]], down);
        }
    }

    /// <summary>
    /// Applies the board configuration to the SoC: display size and LCD type, display
    /// sync pin, SPI flash identity, motion sensor wiring and idle GPIO input levels.
    /// </summary>
    /// <param name="machine">The emulated SoC to configure.</param>
    public void ConfigureHardware(Gpl951xx machine)
    {
        InputSignal? select = Definition.CardSlot?.ChipSelect;
        machine.ConfigureRemovableFlash(select is null ? -1 : select.Port![0] - 'A', select?.Bit ?? 0, select?.ActiveLow ?? true);
        machine.ConfigureDisplay(Definition.Display.Width, Definition.Display.Height,
            Definition.Display.ExternalLcd, Definition.Display.LcdBusWidth);
        InputSignal? sync = Definition.Display.SyncPin;
        machine.ConfigureDisplaySync(sync is null ? -1 : sync.Port![0] - 'A', sync?.Bit ?? 0, sync?.ActiveLow ?? false);
        machine.Bus.Flash.ManufacturerId = Definition.Flash.ManufacturerId;
        machine.Bus.Flash.MemoryType = Definition.Flash.MemoryType;
        if (Definition.Motion is { } motion)
        {
            machine.ConfigureMotionSensor(motion.Clock.Port![0] - 'A', motion.Clock.Bit!.Value,
                motion.Data.Port![0] - 'A', motion.Data.Bit!.Value, motion.Address);
        }
        else
        {
            machine.DisconnectMotionSensor();
        }
        Array.Fill(machine.Buttons, ushort.MaxValue);
        foreach ((string port, ushort value) in Definition.PortDefaults)
        {
            machine.Buttons[port[0] - 'A'] = value;
        }
        Release(machine);
        machine.SetInputDefaults(machine.Buttons);
    }

    /// <summary>Releases every primary button and direction, restoring their idle signal levels.</summary>
    /// <param name="machine">The emulated SoC whose input ports are driven.</param>
    public void Release(Gpl951xx machine)
    {
        if (Definition.MotionContact is { } contact)
        {
            Apply(machine, contact.Signals, false);
        }
        machine.CapacitiveTouchMask = 0;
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

    private static void Apply(Gpl951xx machine, InputSignal[] signals, bool down)
    {
        foreach (InputSignal signal in signals)
        {
            signal.Apply(machine, down);
        }
    }
}
