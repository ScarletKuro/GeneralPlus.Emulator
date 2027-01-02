// SPDX-License-Identifier: GPL-2.0-or-later
using System.Reflection;

namespace GeneralPlus.Hosting;

/// <summary>The source revision this build was made from.</summary>
public static class BuildInfo
{
    private const string SourceRepositoryUrl = "https://github.com/ScarletKuro/GeneralPlus.Emulator";

    /// <summary>Where support for a device can be asked for.</summary>
    public const string DeviceRequestUrl = SourceRepositoryUrl + "/issues/new?template=device_support.yml";

    /// <summary>The full commit hash, or null for a build without one.</summary>
    public static string? FullCommitSha { get; } = ResolveCommitSha();

    /// <summary>The hash's first seven digits, or "local".</summary>
    public static string ShortCommitSha => FullCommitSha is { } sha ? sha[..7] : "local";

    /// <summary>Where the revision's source can be read.</summary>
    public static string CommitUrl => FullCommitSha is { } sha
        ? $"{SourceRepositoryUrl}/commit/{sha}"
        : SourceRepositoryUrl;

    private static string? ResolveCommitSha()
    {
        string? version = typeof(BuildInfo).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrWhiteSpace(version))
        {
            return null;
        }
        int metadataStart = version.LastIndexOf('+');
        if (metadataStart < 0)
        {
            return null;
        }
        string candidate = version[(metadataStart + 1)..];
        return candidate.Length >= 7 && candidate.All(char.IsAsciiHexDigit) ? candidate : null;
    }
}
