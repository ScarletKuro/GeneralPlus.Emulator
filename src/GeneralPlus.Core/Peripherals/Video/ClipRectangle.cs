// SPDX-License-Identifier: BSD-3-Clause
// Managed adaptation of src/renderer.hpp. Copyright David Haywood, Ryan Holtz.
namespace GeneralPlus.Core.Peripherals.Video;

/// <summary>Inclusive pixel bounds of the visible area the PPU renders into.</summary>
/// <param name="MinX">First visible column.</param>
/// <param name="MaxX">Last visible column, inclusive.</param>
/// <param name="MinY">First visible scanline.</param>
/// <param name="MaxY">Last visible scanline, inclusive.</param>
internal readonly record struct ClipRectangle(int MinX, int MaxX, int MinY, int MaxY);
