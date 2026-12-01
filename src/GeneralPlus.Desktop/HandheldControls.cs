// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Hardware;

namespace GeneralPlus.Desktop;

/// <summary>Device wiring loaded from JSON; the core receives generic hardware inputs.</summary>
internal sealed class HandheldControls
{
    private static readonly string[] DirectionNames = ["left", "right", "up", "down"];
    private readonly string[] _buttonIds;

    public DeviceProfile Definition { get; }
    public string Id => Definition.Id;
    public string Name => Definition.Name;
    public int ButtonCount => _buttonIds.Length;
    public bool HasFinger => Definition.Finger is not null;
    public bool HasDirections => HasFinger || HasMotion || HasRotary || Definition.Directions.Count != 0;
    public bool HasMotion => Definition.Motion is not null;
    public bool HasRotary => Definition.Rotary is not null;
    public bool HasSelector => Definition.Selector is not null;
    public bool HasSword => Definition.Sword is not null;
    public bool HasMicrophone => Definition.Microphone is not null;
    public static HandheldControls Default => DeviceProfileCatalog.Default.Fallback;
    public static IReadOnlyList<HandheldControls> All => DeviceProfileCatalog.Default.Profiles;

    public HandheldControls(DeviceProfile definition)
    {
        Definition = definition;
        _buttonIds = definition.Buttons.Keys.Order(StringComparer.Ordinal).ToArray();
    }

    public static HandheldControls Resolve(ReadOnlySpan<byte> game, string selection = "auto")
    {
        return DeviceProfileCatalog.Default.Resolve(game, selection);
    }

    public string ButtonId(int index)
    {
        return _buttonIds[index];
    }

    public int ButtonIndex(string id)
    {
        return Array.IndexOf(_buttonIds, id);
    }

    public string ButtonLabel(int index)
    {
        string id = _buttonIds[index];
        return Definition.Labels.GetValueOrDefault(id, id);
    }

    public void SetButton(Gpl951xx machine, int button, bool down)
    {
        if (button >= 4 && button < 8)
        {
            SetDirection(machine, button - 4, down);
            return;
        }
        if (HasFinger && button == 3)
        {
            Apply(machine, Definition.Finger!.Contact, down);
            return;
        }
        if (button >= 0 && button < _buttonIds.Length)
        {
            Apply(machine, Definition.Buttons[_buttonIds[button]], down);
        }
    }

    public void SetDirection(Gpl951xx machine, int direction, bool down)
    {
        if (!HasMotion && !HasRotary && HasDirections && direction >= 0 && direction < DirectionNames.Length)
        {
            Dictionary<string, InputSignal[]> directions = Definition.Finger?.Directions ?? Definition.Directions;
            Apply(machine, directions[DirectionNames[direction]], down);
        }
    }

    public void ConfigureHardware(Gpl951xx machine)
    {
        machine.Cpu.Timing = Definition.CpuTiming;
        machine.ConfigureDisplay(Definition.Display.Width, Definition.Display.Height, Definition.Display.ExternalLcd);
        InputSignal? sync = Definition.Display.SyncPin;
        machine.ConfigureDisplaySync(sync is null ? -1 : sync.Port![0] - 'A', sync?.Bit ?? 0, sync?.ActiveLow ?? false);
        machine.Bus.Flash.ManufacturerId = Definition.Flash.ManufacturerId;
        machine.Bus.Flash.MemoryType = Definition.Flash.MemoryType;
        if (Definition.Motion is MotionProfile motion)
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

    public void Release(Gpl951xx machine)
    {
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
