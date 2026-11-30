// SPDX-License-Identifier: BSD-3-Clause
// State adapted from src/audio.hpp. Copyright Ryan Holtz, Jonathan Gevaryahu.

namespace GeneralPlus.Core.Audio;

public readonly record struct ImaSoundState(int Signal, int Step, int LoopSignal, int LoopStep, bool Saved);
