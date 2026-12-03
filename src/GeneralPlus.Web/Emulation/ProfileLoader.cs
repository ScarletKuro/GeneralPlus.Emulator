// SPDX-License-Identifier: GPL-2.0-or-later
using System.Reflection;
using GeneralPlus.Devices;

namespace GeneralPlus.Web.Emulation;

/// <summary>Fetches the device profiles from the web root's profiles folder.</summary>
internal static class ProfileLoader
{
    public static async Task<DeviceProfileCatalog> LoadAsync(HttpClient http)
    {
        // The project file records the profile file names; a browser cannot list a directory.
        string names = typeof(ProfileLoader).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(attribute => attribute.Key == "DeviceProfiles").Value ?? "";
        IEnumerable<Task<(string, string)>> downloads = names
            .Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(async name => (name, await http.GetStringAsync("profiles/" + name)));
        return DeviceProfileCatalog.Load(await Task.WhenAll(downloads));
    }
}
