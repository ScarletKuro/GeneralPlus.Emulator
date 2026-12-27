// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Peripherals.Sound;

namespace GeneralPlus.Diagnostics.Sound;

/// <summary>A sound source of a recording that was not silent.</summary>
/// <param name="File">Name of its WAV file.</param>
/// <param name="Channel">Channel number, or null for another source.</param>
/// <param name="Peak">Its loudest sample, 1 being the full range.</param>
/// <param name="PeakSample">When that was, in output samples from the start.</param>
/// <param name="Notes">What the channel started, in order of time.</param>
public sealed record SoundTrack(string File, int? Channel, double Peak, int PeakSample, SoundNote[] Notes);
