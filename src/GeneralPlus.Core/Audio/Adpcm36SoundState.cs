// SPDX-License-Identifier: BSD-3-Clause
// State adapted from src/audio.hpp. Copyright Ryan Holtz, Jonathan Gevaryahu.

namespace GeneralPlus.Core.Audio;

public readonly record struct Adpcm36SoundState(ushort Remaining, ushort Header, short Previous0, short Previous1);
