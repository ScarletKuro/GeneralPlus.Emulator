// SPDX-License-Identifier: GPL-2.0-or-later
using System.Security.Cryptography;
using System.Text;
using GeneralPlus.Devices;
using GeneralPlus.Diagnostics.Scenarios;

namespace GeneralPlus.Diagnostics.Traces;

public sealed record TraceMetadata(int Version, string RomSha256, string? BootSha256, string? SaveSha256,
    string Profile, string ProfileSha256, string? ScriptSha256)
{
    public static TraceMetadata Create(string rom, string? boot, string? save, HandheldControls controls, string? script)
    {
        return new(1, HashFile(rom), boot is null ? null : HashFile(boot), save is null ? null : HashFile(save),
            controls.Id, HashProfile(controls), script is null ? null : HashFile(script));
    }

    public static string HashFile(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    public static string HashProfile(HandheldControls controls) => Convert.ToHexString(
        SHA256.HashData(Encoding.UTF8.GetBytes(DiagnosticJson.Serialize(controls.Definition, DiagnosticJsonContext.Default.DeviceProfile))));

    public void Validate(ReplayScenario scenario)
    {
        if (scenario.Profile is not null && !string.Equals(Profile, scenario.Profile, StringComparison.OrdinalIgnoreCase)
            || scenario.BootMode is not null && scenario.BootMode != (BootSha256 is null ? "independent" : "reference")
            || scenario.RomSha256 is not null && !Equal(RomSha256, scenario.RomSha256)
            || scenario.BootSha256 is not null && !Equal(BootSha256, scenario.BootSha256)
            || scenario.SaveSha256 is not null && !Equal(SaveSha256, scenario.SaveSha256)
            || scenario.ProfileSha256 is not null && !Equal(ProfileSha256, scenario.ProfileSha256))
        {
            throw new InvalidDataException("Scenario ROM, BIOS, initial save or device profile identity does not match.");
        }
    }

    private static bool Equal(string? left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
