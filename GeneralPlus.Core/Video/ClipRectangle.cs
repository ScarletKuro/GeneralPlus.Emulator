// SPDX-License-Identifier: BSD-3-Clause
// Managed adaptation of src/renderer.hpp. Copyright David Haywood, Ryan Holtz.
namespace GeneralPlus.Core.Video;

public readonly record struct ClipRectangle(int MinX, int MaxX, int MinY, int MaxY)
{
    public static ClipRectangle Handheld { get; } = new(0, 127, 0, 127);
}
