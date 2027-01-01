// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>A place where a <see cref="GearLeverProfile"/> stays.</summary>
public sealed class GearNotchProfile
{
    /// <summary>The marking beside it, such as D1.</summary>
    public string Name { get; init; } = "";

    /// <summary>The contacts the lever closes there.</summary>
    public InputSignal[] Signals { get; init; } = [];
}
