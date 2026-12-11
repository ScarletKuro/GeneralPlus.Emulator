// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Interface;

/// <summary>Where the interface shows the game screen, in CSS pixels from the page's top left.</summary>
/// <param name="X">Left edge.</param>
/// <param name="Y">Top edge.</param>
/// <param name="Width">Width.</param>
/// <param name="Height">Height.</param>
/// <param name="PixelRatio">Device pixels per CSS pixel.</param>
public readonly record struct ScreenBounds(double X, double Y, double Width, double Height, double PixelRatio);
