// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>
/// The chip families a profile's <see cref="DeviceProfile.Soc"/> can name. Shipped
/// profiles live in <c>profiles/&lt;family&gt;/</c>, one folder per family.
/// </summary>
public static class SystemOnChip
{
    /// <summary>The GPL951xx family, and the default for profiles that name none.</summary>
    public const string Gpl951xx = "gpl951xx";

    /// <summary>GPL162xx NAND boards.</summary>
    public const string Gpl162xx = "gpl162xx";

    /// <summary>Every family the emulator can build a machine for.</summary>
    public static IReadOnlyList<string> Supported { get; } = [Gpl951xx, Gpl162xx];
}
