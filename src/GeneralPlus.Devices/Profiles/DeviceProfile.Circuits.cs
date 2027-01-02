// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;
using System.Text;
using GeneralPlus.Core.Chips.Gpl162;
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

    /// <summary>
    /// Two word address lines, for example 20 and 21, that the board exchanges between the chip
    /// and its ROM, so that a dump has the parts they select in another order; empty otherwise.
    /// </summary>
    public int[] SwappedRomAddressLines { get; init; } = [];

    /// <summary>
    /// Whether the boot mode pins leave the chip's internal ROM visible below the boot code of
    /// the external one.
    /// </summary>
    public bool InternalRom { get; init; }

    /// <summary>The chip the board's firmware questions, if any.</summary>
    public ChallengeChipProfile? ChallengeChip { get; init; }

    /// <summary>The chip that counts for the board's firmware, if any.</summary>
    public CounterChipProfile? CounterChip { get; init; }

    /// <summary>The bytes of RAM a board that starts from a ROM has next to it; 0 without any.</summary>
    public int ExternalRam { get; init; }

    /// <summary>The pin that selects a motion sensor on the SPI controller while low; null for a sensor on an I²C bus or none.</summary>
    public PinProfile? MotionSelect { get; init; }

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
        if (SwappedRomAddressLines.Length != 0)
        {
            text.Append(CultureInfo.InvariantCulture, $"|SwappedRomAddressLines {string.Join(' ', SwappedRomAddressLines.Order())}");
        }
        if (InternalRom)
        {
            text.Append("|InternalRom");
        }
        if (ChallengeChip is not null)
        {
            text.Append("|ChallengeChip").Append(DescribePins(ChallengeChip.Pins));
        }
        if (CounterChip is not null)
        {
            text.Append("|CounterChip").Append(DescribePins(CounterChip.Pins));
        }
        if (Display.FlippedVertically)
        {
            text.Append("|FlippedLcd");
        }
        if (ExternalRam != 0)
        {
            text.Append(CultureInfo.InvariantCulture, $"|ExternalRam {ExternalRam}");
        }
        if (MotionSelect is not null)
        {
            text.Append(CultureInfo.InvariantCulture, $"|MotionSelect{DescribePins([MotionSelect])} {Motion?.Sensor}");
        }
        return text.ToString();
    }

    private static string DescribePins(IEnumerable<PinProfile> pins)
    {
        return string.Concat(pins.Select(pin => string.Create(CultureInfo.InvariantCulture, $" {pin.Port}{pin.Bit}")));
    }

    /// <summary>Whether no list or pin of the wiring is missing, as JSON's null leaves it.</summary>
    private bool HasCompleteCircuits()
    {
        return SwappedRomAddressLines is not null
            && ArePins(RomBankPins)
            && (Blinker is null || (Blinker.Output is not null && ArePins(Blinker.Stops)))
            && (ChallengeChip is null || (ChallengeChip.Mode is not null && ArePins([.. ChallengeChip.Pins])))
            && (CounterChip is null || ArePins([.. CounterChip.Pins]))
            && Link?.Infrared is null or { Led: not null, Receiver: not null };
    }

    private static bool ArePins(PinProfile?[]? pins) => pins is not null && !pins.Contains(null);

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
        if (SwappedRomAddressLines.Length != 0 && (Cartridge != CartridgeFormat.Rom || RomBankPins.Length != 0 || RomAddressPins
            || SwappedRomAddressLines is not [int first, int second] || !Gpl162xx.CanSwapRomAddressLines(first, second)))
        {
            throw new InvalidDataException("A parallel ROM without other address wiring can have two different address lines from 16 to 23 exchanged.");
        }
        if (InternalRom && (Cartridge != CartridgeFormat.Rom || RomAddressPins))
        {
            throw new InvalidDataException("The internal ROM is visible only next to a parallel ROM without shared address pins.");
        }
        if (ChallengeChip is not null && (ChallengeChip.Mode.Length != 2 || ChallengeChip.Pins.Any(pin => !pin.IsValid)))
        {
            throw new InvalidDataException("A board's challenge chip needs a data, a clock and two mode pins of ports A through D.");
        }
        if (CounterChip is not null && CounterChip.Pins.Any(pin => !pin.IsValid))
        {
            throw new InvalidDataException("A board's counter chip needs a data, a clock and a ready pin of ports A through D.");
        }
        if (ExternalRam != 0 && (Cartridge != CartridgeFormat.Rom || RomBankPins.Length != 0 || RomAddressPins
            || ExternalRam is < 0 or > Gpl162xx.MaximumExternalRamSize || !int.IsPow2(ExternalRam)))
        {
            throw new InvalidDataException("RAM next to a parallel ROM without bank or address pins is a power of two of bytes the external bus reaches.");
        }
        if ((MotionSelect is null) != (Motion is null) || MotionSelect is { IsValid: false }
            || (Motion is not null && Motion is not { Sensor: MotionProfile.Bma150, Clock: null, Data: null }))
        {
            throw new InvalidDataException("A GPL162xx board's motion sensor is a bma150 on the SPI controller, selected by a pin of ports A through D.");
        }
        if (Blinker is not null
            && (!Blinker.Output.IsValid || Blinker.Output is { Port: "B", Bit: 8 } || Blinker.Stops.Length == 0
                || Blinker.Stops.Any(pin => !pin.IsValid) || Blinker.HalfPeriod is < 1 or > 60_000))
        {
            throw new InvalidDataException("A board's oscillator needs an output pin other than B8, at least one stop pin and a half-period from 1 to 60000 ms.");
        }
    }
}
