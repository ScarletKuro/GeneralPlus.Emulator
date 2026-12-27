// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Peripherals.Sound;

/// <summary>A channel that started playing during a recording.</summary>
/// <param name="Sample">Output samples recorded before it.</param>
/// <param name="Channel">The channel as it started. One already playing when the recording began is listed at sample 0.</param>
public sealed record SoundNote(int Sample, SoundChannel Channel);
