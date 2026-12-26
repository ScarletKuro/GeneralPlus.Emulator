// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices;

/// <summary>
/// What an <see cref="ILinkPort"/> did since the previous report: tone or light changes sent and
/// received, received changes that arrived too late to play on time and the latest of
/// them in emulated milliseconds, how often the faster device held a frame back, and the
/// wall milliseconds it waited inside its frames.
/// </summary>
public readonly record struct LinkPortStatistics(
    long SentChanges,
    long ReceivedChanges,
    long LateChanges,
    double LongestLateMilliseconds,
    long HeldFrames,
    double WaitedMilliseconds);
