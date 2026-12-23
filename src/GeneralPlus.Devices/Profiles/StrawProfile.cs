// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>A drinking straw standing in the device, swung to either side to stir and pushed straight down.</summary>
public sealed class StrawProfile
{
    /// <summary>Contacts closed while the straw leans left.</summary>
    public InputSignal[] Left { get; init; } = [];
    /// <summary>Contacts closed while the straw leans right.</summary>
    public InputSignal[] Right { get; init; } = [];
    /// <summary>Contacts closed while the straw is pushed down.</summary>
    public InputSignal[] Push { get; init; } = [];
}
