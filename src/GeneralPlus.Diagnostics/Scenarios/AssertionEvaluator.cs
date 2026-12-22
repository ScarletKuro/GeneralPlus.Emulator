// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Cpu;
using GeneralPlus.Diagnostics.Traces;

namespace GeneralPlus.Diagnostics.Scenarios;

/// <summary>Evaluates scenario assertions against the machine after a frame.</summary>
public static class AssertionEvaluator
{
    /// <summary>
    /// Compares the observation <paramref name="check"/> names with its expected value: numerically
    /// for <c>ram</c>, <c>pc</c>, <c>rtcTicks</c> and <c>nonblack</c>, otherwise as case-insensitive text.
    /// </summary>
    /// <param name="check">The assertion to evaluate.</param>
    /// <param name="machine">The machine after the assertion's frame.</param>
    /// <param name="fingerprint">The machine's fingerprint after that frame, for the hash kinds; null when its chip has none.</param>
    /// <param name="resumed">Whether the run resumed a save, for the <c>resumed</c> kind.</param>
    /// <returns>Null when it holds; otherwise the failure message.</returns>
    /// <exception cref="FormatException">The kind, operator, address or a number is invalid.</exception>
    /// <exception cref="NotSupportedException">The machine's chip does not offer the observation.</exception>
    public static string? Check(ScenarioAssertion check, IMachine machine, FrameFingerprint? fingerprint, bool resumed)
    {
        string actual = check.Kind switch
        {
            "ram" => GuestRam.Read(machine, ParseRamAddress(check.Address, machine.Cpu.Layout)).ToString(CultureInfo.InvariantCulture),
            "pc" => machine.Cpu.ProgramCounter.ToString(CultureInfo.InvariantCulture),
            "sleeping" => machine.Sleeping.ToString().ToLowerInvariant(),
            "resumed" => resumed.ToString().ToLowerInvariant(),
            "rtcTicks" => Fingerprint().RtcTicks.ToString(CultureInfo.InvariantCulture),
            "nonblack" => machine.Pixels.Count(pixel => pixel != 0xff000000).ToString(CultureInfo.InvariantCulture),
            "video" => Fingerprint().Video,
            "machine" => Fingerprint().Machine,
            "audio" => Fingerprint().Audio,
            "flash" => Fingerprint().Flash,
            _ => throw new FormatException($"Unknown assertion kind '{check.Kind}'.")
        };
        FrameFingerprint Fingerprint() => fingerprint
            ?? throw new NotSupportedException($"'{check.Kind}' assertions need a GPL951xx device.");
        bool numeric = check.Kind is "ram" or "pc" or "rtcTicks" or "nonblack";
        int comparison = numeric ? ParseNumber(actual).CompareTo(ParseNumber(check.Expected))
            : StringComparer.OrdinalIgnoreCase.Compare(actual, check.Expected);
        bool passed = check.Operator switch
        {
            "eq" => comparison == 0,
            "ne" => comparison != 0,
            "ge" when numeric => comparison >= 0,
            "le" when numeric => comparison <= 0,
            _ => throw new FormatException($"Invalid assertion operator '{check.Operator}'.")
        };
        return passed ? null : $"Frame {check.Frame}: {check.Kind} {check.Address} expected {check.Operator} {check.Expected}, actual {actual}.";
    }

    /// <summary>Parses a plain RAM word address in the supplied layout; <c>0x</c> marks hexadecimal.</summary>
    /// <exception cref="FormatException">The address is missing, malformed or outside plain RAM.</exception>
    public static uint ParseRamAddress(string? text, UnspMemoryLayout layout)
    {
        if (text is null)
        {
            throw new FormatException("RAM assertions need an address (0x prefix for hexadecimal).");
        }
        ulong address = ParseNumber(text);
        if (address >= layout.RamEnd)
        {
            throw new FormatException($"RAM assertions require plain RAM below word address 0x{layout.RamEnd:x}.");
        }
        return (uint)address;
    }

    /// <summary>Parses an unsigned number: hexadecimal after <c>0x</c>, otherwise decimal.</summary>
    /// <exception cref="FormatException">The text is not such a number.</exception>
    public static ulong ParseNumber(string text) => text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
        ? ulong.Parse(text[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture)
        : ulong.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture);
}
