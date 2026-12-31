// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Devices.Profiles;

/// <summary>
/// One electrical signal an input drives: a GPIO pin with its polarity, a
/// capacitive touch channel, the chip's dedicated power key, or a key in a
/// wireless handle.
/// </summary>
public sealed record InputSignal
{
    /// <summary>The <see cref="Type"/> of a key in a wireless handle.</summary>
    public const string Wireless = "wireless";

    /// <summary>
    /// <c>gpio</c> (the default) for a port pin, <c>touch</c> for a capacitive channel, <c>powerKey</c> for the dedicated
    /// power input, or <c>wireless</c> for a key whose handle sends it.
    /// </summary>
    public string Type { get; init; } = "gpio";
    /// <summary>Uppercase GPIO port letter A–F; required for <c>gpio</c> only.</summary>
    public string? Port { get; init; }
    /// <summary>Pin number 0–15 within <see cref="Port"/>, the channel 0–15 of a <c>touch</c>, or the bit 0–9 a <c>wireless</c> key sets; omitted for <c>powerKey</c>.</summary>
    public int? Bit { get; init; }
    /// <summary>
    /// Whether the pin reads low while active and high while inactive;
    /// required for <c>gpio</c> only.
    /// </summary>
    public bool? ActiveLow { get; init; }

    /// <summary>Checks that the signal is a bare <c>powerKey</c>, a <c>touch</c> with its channel, a <c>wireless</c> key with its bit, or a <c>gpio</c> with port, bit and polarity.</summary>
    /// <exception cref="InvalidDataException">The signal is incomplete or out of range.</exception>
    public void Validate()
    {
        if (Type == "powerKey" && Port is null && Bit is null && ActiveLow is null)
        {
            return;
        }
        if (Type == "touch" && Port is null && Bit is >= 0 and <= 15 && ActiveLow is null)
        {
            return;
        }
        if (Type == Wireless && Port is null && Bit is >= 0 and < WirelessHandleProfile.WordBits && ActiveLow is null)
        {
            return;
        }
        if (Type != "gpio" || Port is null || Port.Length != 1 || Port[0] < 'A' || Port[0] > 'F'
            || Bit is null or < 0 or > 15 || ActiveLow is null)
        {
            throw new InvalidDataException("A signal must be powerKey, touch with bit 0–15, wireless with bit 0–9, or gpio with port A–F, bit 0–15 and activeLow.");
        }
    }

    /// <summary>Whether a <c>gpio</c> signal's pin is at its asserted level; false for the others.</summary>
    /// <param name="machine">The machine whose input is read.</param>
    public bool IsAsserted(IInputPins machine) =>
        Type == "gpio" && ((machine.Buttons[Port![0] - 'A'] >> Bit!.Value) & 1) != (ActiveLow!.Value ? 1 : 0);

    /// <summary>Whether the program drives a <c>gpio</c> signal's pin to its asserted level.</summary>
    /// <param name="machine">The machine whose output is read.</param>
    public bool IsDriven(IInputPins machine) =>
        Type == "gpio" && ((machine.ReadPins(Port![0] - 'A') >> Bit!.Value) & 1) != (ActiveLow!.Value ? 1 : 0);

    /// <summary>
    /// Drives the signal's pin level, touch channel or the power key for the given logical state. A
    /// <c>wireless</c> key has no pin of its own: <see cref="WirelessInput"/> sends it.
    /// </summary>
    /// <param name="machine">The machine whose input is driven.</param>
    /// <param name="active">Whether the signal is asserted, such as a button being pressed.</param>
    public void Apply(IInputPins machine, bool active)
    {
        if (Type == Wireless)
        {
            return;
        }
        if (Type == "powerKey")
        {
            if (machine is not IAccessoryMachine accessories)
            {
                throw new NotSupportedException("This board has no dedicated power key.");
            }
            accessories.SetPowerKey(active);
            return;
        }
        if (Type == "touch")
        {
            if (machine is not IAccessoryMachine accessories)
            {
                throw new NotSupportedException("This board has no capacitive channels.");
            }
            int channel = 1 << Bit!.Value;
            accessories.CapacitiveTouchMask = (ushort)(active
                ? accessories.CapacitiveTouchMask | channel : accessories.CapacitiveTouchMask & ~channel);
            return;
        }
        machine.SetButton(0, ActiveLow!.Value ? active : !active, Port![0] - 'A', Bit!.Value);
    }
}
