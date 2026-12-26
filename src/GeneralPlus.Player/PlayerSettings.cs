// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Hosting;

namespace GeneralPlus.Player;

/// <summary>The player's choices, kept between runs.</summary>
internal sealed record PlayerSettings
{
    /// <summary>Whether speed figures are shown over the game.</summary>
    public bool ShowPerformance { get; init; }

    /// <summary>Whether the device's buttons are shown on screen.</summary>
    public bool ShowControls { get; init; } = true;

    /// <summary>The volume in percent.</summary>
    public int Volume { get; init; } = EmulatorClient.DefaultVolume;

    /// <summary>Whether games run as compiled code where the build supports it.</summary>
    public bool CompiledCode { get; init; } = true;

    /// <summary>The keys that differ from the default; see <see cref="KeyLayout.Changes"/>.</summary>
    public Dictionary<string, string> Keys { get; init; } = [];

    /// <summary>The file of the reference BIOS games start from, or null.</summary>
    public string? BootRom { get; init; }

    /// <summary>Device profiles chosen by hand, by the ROM's SHA-256; see <see cref="Hosting.RememberedProfile"/>.</summary>
    public Dictionary<string, string> Profiles { get; init; } = [];
}
