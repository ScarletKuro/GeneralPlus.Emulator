// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>
/// A finger accessory: a contact sensor plus four direction inputs; it
/// occupies the fourth input slot, leaving at most three primary buttons.
/// </summary>
public sealed class FingerProfile
{
    /// <summary>Signals driven while the finger touches the sensor.</summary>
    public InputSignal[] Contact { get; init; } = [];
    /// <summary>Signals keyed by <c>left</c>, <c>right</c>, <c>up</c> and <c>down</c>; all four are required.</summary>
    public Dictionary<string, InputSignal[]> Directions { get; init; } = new();
}
