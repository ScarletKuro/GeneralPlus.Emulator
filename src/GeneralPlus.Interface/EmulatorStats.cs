// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Interface;

/// <summary>One second of emulation, as the host measured it.</summary>
/// <param name="FramesPerSecond">Emulated frames per second; the hardware runs 30.</param>
/// <param name="AverageFrameTime">Mean milliseconds per emulated frame: emulation, audio and drawing.</param>
/// <param name="WorstFrameTime">The slowest frame, which the frame rate hides.</param>
/// <param name="WorstGap">The longest time between the starts of two frames; 33.3 ms when frames keep time.</param>
/// <param name="Collections">Garbage collections; each pauses a frame.</param>
/// <param name="AllocatedKilobytes">Kilobytes allocated, which drives collections.</param>
public readonly record struct EmulatorStats(double FramesPerSecond, double AverageFrameTime, double WorstFrameTime,
    double WorstGap, int Collections, double AllocatedKilobytes);
