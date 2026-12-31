// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices;

/// <summary>Moves a card's barcode past the reader at a steady hand speed.</summary>
/// <param name="profile">The reader's pins and the code on its cards.</param>
public sealed class BarcodeInput(BarcodeReaderProfile profile)
{
    // A brisk swipe, half a metre per second over 0.5 mm modules; firmware measures
    // widths with a 23 kHz counter and needs each module to span several counts.
    private const ulong ModulesPerSecond = 1000;
    // Blank card before the first bar, so the reader never takes it for a bar.
    private const int Margin = 20;
    private const int Digits = 6;
    private static readonly byte[][] DigitWidths =
    [
        [3, 2, 1, 1], [2, 2, 2, 1], [2, 1, 2, 2], [1, 4, 1, 1], [1, 1, 3, 2],
        [1, 2, 3, 1], [1, 1, 1, 4], [1, 3, 1, 2], [1, 2, 1, 3], [3, 1, 1, 2]
    ];
    // Alternating light and dark, starting with the light margin.
    private int[] _widths = [Margin];
    private int _position;
    private ulong _nextEdge;
    private bool _started;

    /// <summary>Whether a card is passing the reader.</summary>
    public bool Moving { get; private set; }

    /// <summary>Whether the program has the reader switched on; off, it sees no card.</summary>
    public bool IsOn(IInputPins machine) => profile.Enable?.IsDriven(machine) ?? true;

    /// <summary>Starts a swipe; the caller then runs <see cref="Sample"/> on each input tick.</summary>
    /// <param name="number">The card number, 1 to the reader's <see cref="BarcodeReaderProfile.LargestCard"/>.</param>
    public void Swipe(int number)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(number, profile.LargestCard);
        _widths = profile.Symbology == BarcodeSymbology.WideNarrow ? WideNarrowWidths(number) : DigitCodeWidths(number);
        _position = 0;
        _started = false;
        Moving = true;
    }

    private static int[] DigitCodeWidths(int number)
    {
        ReadOnlySpan<int> digits =
        [
            0, number / 1000, number / 100 % 10, number / 10 % 10, number % 10,
            ((number / 1000) + (number / 100 % 10) + (number / 10 % 10) + (number % 10)) % 10
        ];
        int[] widths = new int[4 + (4 * Digits)];
        widths[0] = Margin;
        widths.AsSpan(1, 3).Fill(1);
        for (int digit = 0; digit < Digits; digit++)
        {
            for (int bar = 0; bar < 4; bar++)
            {
                widths[4 + (digit * 4) + bar] = DigitWidths[digits[digit]][bar];
            }
        }
        return widths;
    }

    private static int[] WideNarrowWidths(int number)
    {
        List<int> widths = [Margin, 1, 2];
        for (int bit = 0; bit < BarcodeReaderProfile.WideNarrowBits; bit++)
        {
            bool set = ((number >> bit) & 1) != 0;
            widths.Add(set ? 2 : 1);
            widths.Add(set ? 1 : 2);
        }
        // Firmware allows for a wider gap before the lead-out when it tells the last bit.
        widths[^1]++;
        widths.AddRange([1, 1, 1]);
        if (number >> BarcodeReaderProfile.WideNarrowBits == 0)
        {
            widths.AddRange([1, 1]);
        }
        return [.. widths];
    }

    /// <summary>Machine time before which sampling changes nothing the machine can observe.</summary>
    internal ulong NextChange => !Moving ? ulong.MaxValue : _started ? _nextEdge : 0;

    /// <summary>Drives the pin for the machine time of one input tick.</summary>
    public void Sample(IInputPins machine, ulong ticksPerSecond, ulong cycles)
    {
        if (!Moving)
        {
            return;
        }
        ulong module = ticksPerSecond / ModulesPerSecond;
        if (!_started)
        {
            _started = true;
            _nextEdge = cycles + ((ulong)_widths[0] * module);
        }
        while (Moving && cycles >= _nextEdge)
        {
            _position++;
            Moving = _position < _widths.Length;
            profile.Signal.Apply(machine, Moving && _position % 2 == 1 && IsOn(machine));
            _nextEdge += Moving ? (ulong)_widths[_position] * module : 0;
        }
    }

    /// <summary>Takes the card away.</summary>
    public void Stop(IInputPins machine)
    {
        Moving = false;
        profile.Signal.Apply(machine, false);
    }

    /// <summary>An independent copy, movements under way included.</summary>
    internal BarcodeInput Copy()
    {
        var copy = (BarcodeInput)MemberwiseClone();
        copy._widths = [.. _widths];
        return copy;
    }
}
