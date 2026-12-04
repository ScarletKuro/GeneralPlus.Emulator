// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Replay;

/// <summary>A finished replay: per-frame records and per-second fingerprints, with the fastest host times of all runs.</summary>
/// <param name="Device">Name of the device profile that ran.</param>
/// <param name="Scenario">Scenario name, or "attract" for the built-in input.</param>
/// <param name="Resumed">Whether the run resumed a save's running checkpoint rather than booting.</param>
internal sealed record ReplayResult(string Device, string Scenario, bool Resumed, FrameRecord[] Frames, TraceSecond[] Seconds);
