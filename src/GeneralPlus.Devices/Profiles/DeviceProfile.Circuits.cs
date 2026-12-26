// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;
using System.Text;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Devices.Profiles;

public sealed partial class DeviceProfile
{
    /// <summary>
    /// The pins driving the top address lines of a ROM larger than 8 MiB, lowest line first;
    /// empty on boards whose ROM the chip reaches directly.
    /// </summary>
    public PinProfile[] RomBankPins { get; init; } = [];

    /// <summary>The oscillator the board's firmware checks for, if any.</summary>
    public BlinkerProfile? Blinker { get; init; }

    /// <summary>Whether another board has the same storage and circuits, so that a running machine can take its controls.</summary>
    internal bool HasCircuitsOf(DeviceProfile other)
    {
        // Infrared wiring holds nothing a save records, so it is no part of the hardware identity.
        return Eeprom == other.Eeprom && DescribeCircuits() == other.DescribeCircuits()
            && Link?.Infrared == other.Link?.Infrared;
    }

    /// <summary>The ROM bank pins and oscillator as text for the hardware identity; empty on boards with neither.</summary>
    private string DescribeCircuits()
    {
        var text = new StringBuilder();
        if (RomBankPins.Length != 0)
        {
            text.Append("|RomBankPins").Append(DescribePins(RomBankPins));
        }
        if (Blinker is not null)
        {
            text.Append(CultureInfo.InvariantCulture,
                $"|Blinker{DescribePins([Blinker.Output])}{DescribePins(Blinker.Stops)} {Blinker.HalfPeriod}");
        }
        return text.ToString();
    }

    private static string DescribePins(IEnumerable<PinProfile> pins)
    {
        return string.Concat(pins.Select(pin => string.Create(CultureInfo.InvariantCulture, $" {pin.Port}{pin.Bit}")));
    }

    private void ValidateCircuits()
    {
        if (RomBankPins.Length > 4 || RomBankPins.Any(pin => !pin.IsValid)
            || (RomBankPins.Length != 0 && Cartridge != CartridgeFormat.Rom))
        {
            throw new InvalidDataException("Up to four pins of ports A through D select the bank of a parallel ROM.");
        }
        if (Blinker is not null
            && (!Blinker.Output.IsValid || Blinker.Output is { Port: "B", Bit: 8 } || Blinker.Stops.Length == 0
                || Blinker.Stops.Any(pin => !pin.IsValid) || Blinker.HalfPeriod is < 1 or > 60_000))
        {
            throw new InvalidDataException("A board's oscillator needs an output pin other than B8, at least one stop pin and a half-period from 1 to 60000 ms.");
        }
    }
}
