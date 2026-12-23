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
    /// <summary>Colour of the handle in the frontends' picture, as <c>#RRGGBB</c>.</summary>
    public string Handle { get; init; } = "#3A4256";
    /// <summary>Colour of the pattern on the handle.</summary>
    public string Wrap { get; init; } = "#A7C3FF";
    /// <summary>Colour of the guard, or null for a sword without one.</summary>
    public string? Guard { get; init; }
    /// <summary>Colour of the blade.</summary>
    public string Blade { get; init; } = "#C9D3E3";
}
