// SPDX-License-Identifier: BSD-3-Clause
// State adapted from src/audio.hpp. Copyright Ryan Holtz, Jonathan Gevaryahu.

namespace GeneralPlus.Core.Peripherals.Sound;

/// <summary>Snapshot of one SPU channel's IMA ADPCM decoder.</summary>
/// <param name="Signal">Current decoded 16-bit signal level.</param>
/// <param name="Step">Current index into the 89-entry step-size table.</param>
/// <param name="LoopSignal">Signal level saved at the loop point.</param>
/// <param name="LoopStep">Step index saved at the loop point.</param>
/// <param name="Saved">Whether the loop-point state has been captured.</param>
public readonly record struct ImaSoundState(int Signal, int Step, int LoopSignal, int LoopStep, bool Saved);
