// SPDX-License-Identifier: GPL-2.0-or-later
using System.Security.Cryptography;
using System.Text;
using GeneralPlus.Devices;
using GeneralPlus.Diagnostics.Scenarios;

namespace GeneralPlus.Diagnostics.Traces;

/// <summary>
/// The identity of a run, by SHA-256: what a frame archive was recorded from,
/// so a baseline is only compared with a run of the same inputs.
/// </summary>
/// <param name="Version">Format version; only 1 is defined.</param>
/// <param name="RomSha256">Hash of the game image.</param>
/// <param name="BootSha256">Hash of the reference BIOS; null in independent mode.</param>
/// <param name="SaveSha256">Hash of the initial save; null when booting.</param>
/// <param name="Profile">The device profile id.</param>
/// <param name="ProfileSha256">Hash of the profile configuration.</param>
/// <param name="ScriptSha256">Hash of the input script; null for the attract input.</param>
public sealed record TraceMetadata(int Version, string RomSha256, string? BootSha256, string? SaveSha256,
    string Profile, string ProfileSha256, string? ScriptSha256)
{
    /// <summary>Hashes the files and profile a run uses.</summary>
    public static TraceMetadata Create(string rom, string? boot, string? save, HandheldControls controls, string? script)
    {
        return new(1, HashFile(rom), boot is null ? null : HashFile(boot), save is null ? null : HashFile(save),
            controls.Id, HashProfile(controls), script is null ? null : HashFile(script));
    }

    /// <summary>Uppercase hexadecimal SHA-256 of a file.</summary>
    public static string HashFile(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    /// <summary>Hash of a profile's configuration, serialized as JSON.</summary>
    public static string HashProfile(HandheldControls controls) => Convert.ToHexString(
        SHA256.HashData(Encoding.UTF8.GetBytes(DiagnosticJson.Serialize(controls.Definition, DiagnosticJsonContext.Default.DeviceProfile))));

    /// <summary>Checks that this run matches every identity <paramref name="scenario"/> declares.</summary>
    /// <exception cref="InvalidDataException">The ROM, BIOS, initial save, boot mode or profile differs.</exception>
    public void Validate(ReplayScenario scenario)
    {
        if ((scenario.Profile is not null && !string.Equals(Profile, scenario.Profile, StringComparison.OrdinalIgnoreCase))
            || (scenario.BootMode is not null && scenario.BootMode != (BootSha256 is null ? "independent" : "reference"))
            || (scenario.RomSha256 is not null && !Equal(RomSha256, scenario.RomSha256))
            || (scenario.BootSha256 is not null && !Equal(BootSha256, scenario.BootSha256))
            || (scenario.SaveSha256 is not null && !Equal(SaveSha256, scenario.SaveSha256))
            || (scenario.ProfileSha256 is not null && !Equal(ProfileSha256, scenario.ProfileSha256)))
        {
            throw new InvalidDataException("Scenario ROM, BIOS, initial save or device profile identity does not match.");
        }
    }

    private static bool Equal(string? left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
