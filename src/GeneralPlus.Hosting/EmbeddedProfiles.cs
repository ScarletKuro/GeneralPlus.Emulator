// SPDX-License-Identifier: GPL-2.0-or-later
using System.Reflection;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Hosting;

/// <summary>The device profiles an app carries as resources named "profile:FAMILY/FILE.json".</summary>
public static class EmbeddedProfiles
{
    private const string Prefix = "profile:";

    /// <summary>Load the catalog from the profiles embedded in <paramref name="assembly"/>.</summary>
    public static DeviceProfileCatalog Load(Assembly assembly)
    {
        return DeviceProfileCatalog.Load(Read(assembly));
    }

    private static IEnumerable<(string Name, string Json)> Read(Assembly assembly)
    {
        foreach (string resource in assembly.GetManifestResourceNames())
        {
            if (!resource.StartsWith(Prefix, StringComparison.Ordinal))
            {
                continue;
            }
            using Stream stream = assembly.GetManifestResourceStream(resource)
                ?? throw new InvalidDataException($"Embedded profile '{resource}' is missing.");
            using var reader = new StreamReader(stream);
            // Resource names keep the separator of the system that built them.
            yield return (resource[Prefix.Length..].Replace('\\', '/'), reader.ReadToEnd());
        }
    }
}
