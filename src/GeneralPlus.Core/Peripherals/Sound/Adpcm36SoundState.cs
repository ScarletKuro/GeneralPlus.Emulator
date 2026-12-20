// SPDX-License-Identifier: BSD-3-Clause
// State adapted from src/audio.hpp. Copyright Ryan Holtz, Jonathan Gevaryahu.

namespace GeneralPlus.Core.Peripherals.Sound;

/// <summary>Snapshot of one SPU channel's 36-sample ADPCM block decoder.</summary>
/// <param name="Remaining">Data words left to decode in the current block; zero means the next word read is a block header.</param>
/// <param name="Header">Current block header: bits 0-3 are the residual shift, bits 4-8 the predictor filter index and bits 9-13 the block's sample count minus one.</param>
/// <param name="Previous0">Most recent decoded sample, used by the second-order predictor.</param>
/// <param name="Previous1">Decoded sample before <paramref name="Previous0"/>, used by the second-order predictor.</param>
public readonly record struct Adpcm36SoundState(ushort Remaining, ushort Header, short Previous0, short Previous1);
