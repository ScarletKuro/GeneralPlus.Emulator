// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices;

// The removable accessory and, where the board reads one, how far it is pushed in.
public sealed partial class DeviceInputs
{
    // The accessory whose contacts are closed; the selected one, except while the last is still coming out.
    private int _fittedAccessory = -1;
    private int _accessoryDepth;
    private ulong _slotEmptyUntil;

    /// <summary>The accessory choice last selected.</summary>
    public int SelectedAccessory { get; private set; } = -1;

    /// <summary>
    /// Selects an accessory choice on the board's selector pins. One that slides in is first pulled
    /// out at its own speed, and the next follows once the slot has been empty for a moment.
    /// </summary>
    public void SelectAccessory(int index)
    {
        SelectorProfile? profile = _controls.Selector;
        Require(profile is not null && index >= 0 && index < profile.Choices.Length, InputActions.SelectorSelect);
        SelectedAccessory = index;
        _accessoryDepth = 0;
        if (profile.Encoder is null)
        {
            FitAccessory(profile, index);
        }
        else if (_fittedAccessory != index)
        {
            ChangeAccessory(profile, Accessories.Cycles);
        }
        UpdateSampling();
    }

    /// <summary>Moves the selected accessory towards a depth, from 0 (out) to its encoder's travel.</summary>
    public void MoveAccessory(int depth)
    {
        Require(_controls.Selector?.Encoder is { } encoder && depth >= 0 && depth <= encoder.MaximumPosition
            && (SelectedAccessory > 0 || depth == 0), InputActions.SelectorDepth);
        _accessoryDepth = depth;
        UpdateSampling();
    }

    /// <summary>Whether an accessory that slides is being changed, or is not yet as deep as it is held.</summary>
    private bool AccessoryMoving => _controls.Selector?.Encoder is not null
        && (_fittedAccessory != SelectedAccessory || Rotary?.Position != _accessoryDepth);

    // Fitting waits for an empty slot; otherwise only the encoder moves.
    private ulong NextAccessoryChange()
    {
        if (_controls.Selector?.Encoder is null || _fittedAccessory == SelectedAccessory)
        {
            return Rotary?.NextChange ?? 0;
        }
        if (_fittedAccessory <= 0)
        {
            return _slotEmptyUntil;
        }
        return Rotary is { Position: not 0 } ? Rotary.NextChange : 0;
    }

    // Pulls the last accessory out, leaves the slot empty for as long as contacts settle, as
    // changing by hand does and firmware waits for, and then fits the selected one.
    private void ChangeAccessory(SelectorProfile profile, ulong cycles)
    {
        if (_fittedAccessory > 0 && Rotary is { Position: 0 } && profile.Encoder is { } encoder)
        {
            FitAccessory(profile, 0);
            _slotEmptyUntil = cycles + (Accessories.CyclesPerSecond / 30 * (ulong)encoder.EntryFrames);
        }
        if (_fittedAccessory <= 0 && cycles >= _slotEmptyUntil)
        {
            FitAccessory(profile, SelectedAccessory);
        }
    }

    private void FitAccessory(SelectorProfile profile, int index)
    {
        if (profile.Encoder is not null)
        {
            Rotary?.Reset(Accessories);
        }
        int value = profile.Choices[index].Value;
        if (Wireless is not null && profile.Pins[0].Type == InputSignal.Wireless)
        {
            int bits = 0;
            for (int bit = 0; bit < profile.Pins.Length; bit++)
            {
                bits |= ((value >> bit) & 1) << profile.Pins[bit].Bit!.Value;
            }
            Wireless.Attach(bits);
            _fittedAccessory = index;
            return;
        }
        for (int bit = 0; bit < profile.Pins.Length; bit++)
        {
            InputSignal pin = profile.Pins[bit];
            bool active = (value & (1 << bit)) != 0;
            Accessories.SetInputDefault(pin.Port![0] - 'A', pin.Bit!.Value, pin.ActiveLow!.Value ? !active : active);
        }
        _fittedAccessory = index;
    }

    private void SampleAccessory(ulong cycles)
    {
        if (_controls.Selector is not { Encoder: not null } profile || Rotary is null)
        {
            return;
        }
        if (_fittedAccessory != SelectedAccessory)
        {
            ChangeAccessory(profile, cycles);
        }
        Rotary.Target = _fittedAccessory == SelectedAccessory ? _accessoryDepth : 0;
    }
}
