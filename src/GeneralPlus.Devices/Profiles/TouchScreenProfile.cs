// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>Capacitive channels for the four screen quadrants, in row order.</summary>
public sealed class TouchScreenProfile
{
    /// <summary>Physical channels for upper-left, upper-right, lower-left and lower-right.</summary>
    public int[] Channels { get; init; } = [];
}
