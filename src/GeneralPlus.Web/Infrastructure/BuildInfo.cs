// SPDX-License-Identifier: GPL-2.0-or-later
using System.Reflection;

namespace GeneralPlus.Web.Infrastructure;

internal static class BuildInfo
{
    private const string SourceRepositoryUrl = "https://github.com/ScarletKuro/GeneralPlus.Emulator";

    public static string? FullCommitSha { get; } = ResolveCommitSha();

    public static string ShortCommitSha => FullCommitSha is { } sha ? sha[..7] : "local";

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
