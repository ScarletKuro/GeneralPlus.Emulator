// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>Two three-position handles. Each closes one contact at the middle stop and another at full travel.</summary>
public sealed class TrainLeversProfile
{
    /// <summary>Light and full braking. Both open releases the brake.</summary>
    public InputSignal[] Brake { get; init; } = [];

    /// <summary>Slow and fast. Both open cuts power.</summary>
    public InputSignal[] Power { get; init; } = [];
}
