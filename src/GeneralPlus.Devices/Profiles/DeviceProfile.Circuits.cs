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

    /// <summary>
    /// Whether the ROM's address lines from A18 run through the pins they share with D10 to
    /// D15, which the firmware takes over to show a game anywhere in the ROM.
    /// </summary>
    public bool RomAddressPins { get; init; }

    /// <summary>The chip the board's firmware questions, if any.</summary>
    public ChallengeChipProfile? ChallengeChip { get; init; }

    /// <summary>Whether another board has the same storage and circuits, so that a running machine can take its controls.</summary>
    internal bool HasCircuitsOf(DeviceProfile other)
    {
        // Infrared wiring holds nothing a save records, so it is no part of the hardware identity.
        return Eeprom == other.Eeprom && DescribeCircuits() == other.DescribeCircuits()
            && Link?.Infrared == other.Link?.Infrared;
    }

    /// <summary>The board's circuits as text for the hardware identity; empty on boards without any.</summary>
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
        if (RomAddressPins)
        {
            text.Append("|RomAddressPins");
        }
        if (ChallengeChip is not null)
        {
            text.Append("|ChallengeChip").Append(DescribePins(ChallengeChip.Pins));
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
        if (RomAddressPins && (RomBankPins.Length != 0 || Cartridge != CartridgeFormat.Rom))
        {
            throw new InvalidDataException("The shared address pins belong to a parallel ROM without bank pins.");
        }
        if (ChallengeChip is not null && (ChallengeChip.Mode.Length != 2 || ChallengeChip.Pins.Any(pin => !pin.IsValid)))
        {
            throw new InvalidDataException("A board's challenge chip needs a data, a clock and two mode pins of ports A through D.");
        }
        if (Blinker is not null
            && (!Blinker.Output.IsValid || Blinker.Output is { Port: "B", Bit: 8 } || Blinker.Stops.Length == 0
                || Blinker.Stops.Any(pin => !pin.IsValid) || Blinker.HalfPeriod is < 1 or > 60_000))
        {
            throw new InvalidDataException("A board's oscillator needs an output pin other than B8, at least one stop pin and a half-period from 1 to 60000 ms.");
        }
    }
}
