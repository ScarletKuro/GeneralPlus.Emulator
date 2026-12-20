// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices;

/// <summary>
/// What a <see cref="LinkPort"/> did since the previous report: tone changes sent and
/// received, received changes that arrived too late to play on time and the latest of
/// them in emulated milliseconds, and how often the faster device held a frame back.
/// </summary>
public readonly record struct LinkPortStatistics(
    long SentChanges,
    long ReceivedChanges,
    long LateChanges,
    double LongestLateMilliseconds,
    long HeldFrames);
