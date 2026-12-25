// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Hosting;

/// <summary>A press or release within one emulated frame.</summary>
/// <param name="Input">Input index, a <c>HandheldControls</c> slot.</param>
/// <param name="Down">True for a press.</param>
/// <param name="Position">When it happens: 0 at the start of the frame, 1 at its end.</param>
public readonly record struct InputChange(int Input, bool Down, double Position);
