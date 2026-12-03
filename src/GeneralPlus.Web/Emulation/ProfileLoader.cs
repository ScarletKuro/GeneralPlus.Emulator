// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;

namespace GeneralPlus.Web.Emulation;

/// <summary>Fetches the device profiles from the web root's profiles folder.</summary>
internal static class ProfileLoader
{
    public static async Task<DeviceProfileCatalog> LoadAsync(HttpClient http)
    {
        // A browser cannot list a directory; the build writes the file names to index.txt.
        string index = await http.GetStringAsync("profiles/index.txt");
        IEnumerable<Task<(string, string)>> downloads = index
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(async name => (name, await http.GetStringAsync("profiles/" + name)));
        return DeviceProfileCatalog.Load(await Task.WhenAll(downloads));
    }
}
