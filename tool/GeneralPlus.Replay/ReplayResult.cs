// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;

namespace GeneralPlus.Replay;

/// <summary>A finished replay: per-frame records and per-second fingerprints, with the fastest host times of all runs.</summary>
/// <param name="Device">Name of the device profile that ran.</param>
/// <param name="Scenario">Scenario name, or "attract" for the built-in input.</param>
/// <param name="Resumed">Whether the run resumed a save's running checkpoint rather than booting.</param>
/// <param name="LoopRecordings">The last run's loop fast-forward recordings and their fingerprint; null on a chip without fast-forward.</param>
internal sealed record ReplayResult(string Device, string Scenario, bool Resumed, FrameRecord[] Frames, TraceSecond[] Seconds,
    LoopRecordingStatistics? LoopRecordings);
