// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json.Serialization;

namespace GeneralPlus.Diagnostics.Scenarios;

/// <summary>
/// A timed input scenario: device actions by frame, assertions and screenshot
/// frames, optionally bound to the ROM, BIOS, save and profile it was recorded with.
/// </summary>
public sealed class ReplayScenario
{
    /// <summary>Format version; only 1 is defined.</summary>
    public int Version { get; set; } = 1;

    /// <summary>A name for reports.</summary>
    public string Name { get; set; } = "replay";

    /// <summary>Frames the scenario runs.</summary>
    public int Frames { get; set; }

    /// <summary>The profile id to run with; null to detect it from the ROM.</summary>
    public string? Profile { get; set; }

    /// <summary>SHA-256 of the ROM the scenario requires; null for any ROM.</summary>
    public string? RomSha256 { get; set; }

    /// <summary>SHA-256 of the reference BIOS it requires; null for any or none.</summary>
    public string? BootSha256 { get; set; }

    /// <summary><c>independent</c> or <c>reference</c> when the scenario requires that boot mode; null for either.</summary>
    public string? BootMode { get; set; }

    /// <summary>The save to resume from, relative to the scenario file; null to boot.</summary>
    public string? InitialSave { get; set; }

    /// <summary>SHA-256 of the initial save it requires.</summary>
    public string? SaveSha256 { get; set; }

    /// <summary>Hash of the profile configuration it requires.</summary>
    public string? ProfileSha256 { get; set; }

    /// <summary>Device actions in frame order.</summary>
    public List<InputEvent> Events { get; set; } = [];

    /// <summary>Checks made after given frames.</summary>
    public List<ScenarioAssertion> Assertions { get; set; } = [];

    /// <summary>Completed-frame counts after which tools take a screenshot.</summary>
    public List<int> Screenshots { get; set; } = [];

    /// <summary>
    /// Whether the scenario was imported from a text input script rather than
    /// read as JSON. Not stored: JSON scenarios are recordings and fixtures,
    /// which replay without saving over the game.
    /// </summary>
    [JsonIgnore]
    public bool FromTextScript { get; set; }

    /// <summary>Checks the version, frame count, event order and that every frame reference lies within the scenario.</summary>
    /// <exception cref="FormatException">The scenario is inconsistent.</exception>
    public void Validate()
    {
        if (Version != 1 || Frames <= 0 || string.IsNullOrWhiteSpace(Name)
            || Events is null || Assertions is null || Screenshots is null)
        {
            throw new FormatException("A scenario needs version 1, a name, positive frames and non-null lists.");
        }
        int previous = -1;
        foreach (InputEvent input in Events)
        {
            if (input is null || input.Frame < previous || input.Frame < 0 || input.Frame >= Frames || string.IsNullOrWhiteSpace(input.Action))
            {
                throw new FormatException("Scenario events must be ordered and lie before the final frame.");
            }
            previous = input.Frame;
        }
        if (Assertions.Any(check => check.Frame < 1 || check.Frame > Frames)
            || Screenshots.Any(frame => frame < 1 || frame > Frames))
        {
            throw new FormatException("Assertion and screenshot frames must lie between 1 and Frames.");
        }
    }
}
