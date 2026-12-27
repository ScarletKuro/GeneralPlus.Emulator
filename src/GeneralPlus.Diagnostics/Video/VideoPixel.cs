// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Video;

/// <summary>Where a pixel of the picture comes from.</summary>
/// <param name="X">Column of the picture as shown.</param>
/// <param name="Y">Line of the picture as shown.</param>
/// <param name="Shown">The ARGB colour of the last completed frame.</param>
/// <param name="Drawn">The ARGB colour the registers give now; another one than shown after a line interrupt changed them, or while the screen shows a picture drawn earlier.</param>
/// <param name="Sources">Everything that has a pixel there, the topmost first.</param>
public sealed record VideoPixel(int X, int Y, uint Shown, uint Drawn, VideoSource[] Sources);
