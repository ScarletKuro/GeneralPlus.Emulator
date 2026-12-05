// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>One sword a <see cref="SwordProfile"/> can insert, recognised by its identity contacts.</summary>
public sealed class SwordIdentity
{
    /// <summary>Name shown when selecting the sword.</summary>
    public string Name { get; init; } = "";
    /// <summary>
    /// Two-bit pattern 1–3 asserted on the identity pins while the sword is
    /// inserted, bit 0 driving the first pin.
    /// </summary>
    public int Value { get; init; }
}
