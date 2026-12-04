// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json.Serialization;

namespace GeneralPlus.Diagnostics;

public sealed class ReplayScenario
{
    public int Version { get; set; } = 1;
    public string Name { get; set; } = "replay";
    public int Frames { get; set; }
    public string? Profile { get; set; }
    public string? RomSha256 { get; set; }
    public string? BootSha256 { get; set; }
    public string? BootMode { get; set; }
    public string? InitialSave { get; set; }
    public string? SaveSha256 { get; set; }
    public string? ProfileSha256 { get; set; }
    public List<InputEvent> Events { get; set; } = [];
    public List<ScenarioAssertion> Assertions { get; set; } = [];
    public List<int> Screenshots { get; set; } = [];

    /// <summary>
    /// Whether the scenario was imported from a text input script rather than
    /// read as JSON. Not stored: JSON scenarios are recordings and fixtures,
    /// which replay without saving over the game.
    /// </summary>
    [JsonIgnore]
    public bool FromTextScript { get; set; }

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
        if (Assertions.Any(check => check is null || check.Frame < 1 || check.Frame > Frames)
            || Screenshots.Any(frame => frame < 1 || frame > Frames))
        {
            throw new FormatException("Assertion and screenshot frames must lie between 1 and Frames.");
        }
    }
}
