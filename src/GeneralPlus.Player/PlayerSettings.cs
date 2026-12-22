// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Player;

/// <summary>The player's choices, kept between runs.</summary>
internal sealed record PlayerSettings
{
    /// <summary>Whether speed figures are shown over the game.</summary>
    public bool ShowPerformance { get; init; }

    /// <summary>Whether the device's buttons are shown on screen.</summary>
    public bool ShowControls { get; init; } = true;

    /// <summary>Whether games run as compiled code where the build supports it.</summary>
    public bool CompiledCode { get; init; } = true;

    /// <summary>Device profiles chosen by hand, by the ROM's SHA-256.</summary>
    public Dictionary<string, string> Profiles { get; init; } = [];
}
