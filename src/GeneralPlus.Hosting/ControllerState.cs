// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;

namespace GeneralPlus.Hosting;

/// <summary>What a game controller's player holds. The default is a controller at rest.</summary>
/// <param name="Buttons">A bit for each held <see cref="ControllerButton"/>.</param>
/// <param name="LeftX">The left stick, from -1 (left) to 1 (right).</param>
/// <param name="LeftY">The left stick, from -1 (up) to 1 (down).</param>
/// <param name="RightX">The right stick, from -1 (left) to 1 (right).</param>
/// <param name="RightY">The right stick, from -1 (up) to 1 (down).</param>
public readonly record struct ControllerState(int Buttons, double LeftX = 0, double LeftY = 0, double RightX = 0, double RightY = 0)
{
    /// <summary>Whether <paramref name="button"/> is held.</summary>
    public bool Holds(ControllerButton button) => (Buttons & (1 << (int)button)) != 0;
}
