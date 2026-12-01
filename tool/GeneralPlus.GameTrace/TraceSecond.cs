// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.GameTrace;

/// <summary>Machine state fingerprint after one emulated second, and the host time it took.</summary>
internal sealed record TraceSecond(
    int Second,
    string State,
    string Audio,
    ulong Instructions,
    ulong Cycles,
    long HostMilliseconds)
{
    private const string HostField = " host_ms=";

    /// <summary>The deterministic part of the line; host time varies between runs.</summary>
    public string Fingerprint => $"second={Second} state={State} audio={Audio} instructions={Instructions} cycles={Cycles}";

    public override string ToString()
    {
        return Fingerprint + HostField + HostMilliseconds;
    }

    public static string FingerprintOf(string line)
    {
        int host = line.IndexOf(HostField, StringComparison.Ordinal);
        return host < 0 ? line : line[..host];
    }
}
