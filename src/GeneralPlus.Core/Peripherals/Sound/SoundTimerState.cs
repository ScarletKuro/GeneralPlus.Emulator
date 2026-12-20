// SPDX-License-Identifier: BSD-3-Clause
// State adapted from src/audio.hpp. Copyright Ryan Holtz, Jonathan Gevaryahu.

namespace GeneralPlus.Core.Peripherals.Sound;

/// <summary>Snapshot of one SPU channel's interrupt timer.</summary>
/// <param name="Period">Repeat interval in seconds; a very large value means the timer does not repeat.</param>
/// <param name="Remaining">Seconds until the timer next fires.</param>
/// <param name="Parameter">Callback parameter stored when the timer was last armed.</param>
public readonly record struct SoundTimerState(double Period, double Remaining, int Parameter);
