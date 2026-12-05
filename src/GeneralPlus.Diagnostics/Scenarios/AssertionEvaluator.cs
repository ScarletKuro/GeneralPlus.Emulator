// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;
using GeneralPlus.Core.Hardware;
using GeneralPlus.Diagnostics.Traces;

namespace GeneralPlus.Diagnostics.Scenarios;

public static class AssertionEvaluator
{
    public static string? Check(ScenarioAssertion check, Gpl951xx machine, FrameFingerprint fingerprint, bool resumed)
    {
        string actual = check.Kind switch
        {
            "ram" => machine.Bus.Memory[ParseRamAddress(check.Address)].ToString(CultureInfo.InvariantCulture),
            "pc" => machine.Cpu.ProgramCounter.ToString(CultureInfo.InvariantCulture),
            "sleeping" => machine.Sleeping.ToString().ToLowerInvariant(),
            "resumed" => resumed.ToString().ToLowerInvariant(),
            "rtcTicks" => machine.Rtc.Ticks.ToString(CultureInfo.InvariantCulture),
            "nonblack" => machine.Pixels.Count(pixel => pixel != 0xff000000).ToString(CultureInfo.InvariantCulture),
            "video" => fingerprint.Video,
            "machine" => fingerprint.Machine,
            "audio" => fingerprint.Audio,
            "flash" => fingerprint.Flash,
            _ => throw new FormatException($"Unknown assertion kind '{check.Kind}'.")
        };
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

    public static uint ParseRamAddress(string? text)
    {
        if (text is null)
        {
            throw new FormatException("RAM assertions need an address (0x prefix for hexadecimal).");
        }
        ulong address = ParseNumber(text);
        if (address >= 0x7000)
        {
            throw new FormatException("RAM assertions require plain RAM below word address 0x7000.");
        }
        return (uint)address;
    }

    public static ulong ParseNumber(string text) => text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
        ? ulong.Parse(text[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture)
        : ulong.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture);
}
