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
            .Select(name => DownloadAsync(http, name));
        return DeviceProfileCatalog.Load(await Task.WhenAll(downloads));
    }

    private static async Task<(string Name, string Json)> DownloadAsync(HttpClient http, string name)
    {
        using HttpResponseMessage response = await http.GetAsync("profiles/" + name);
        string json = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode || json.Length == 0)
        {
            // Name what the server sent; an empty or failed response is a hosting problem.
            throw new InvalidDataException($"profiles/{name} returned HTTP {(int)response.StatusCode} "
                + $"({response.Content.Headers.ContentType?.ToString() ?? "no type"}, "
                + $"encoding {string.Join(",", response.Content.Headers.ContentEncoding.DefaultIfEmpty("none"))}, "
                + $"declared length {response.Content.Headers.ContentLength?.ToString() ?? "none"}, "
                + $"{json.Length} characters received).");
        }
        return (name, json);
    }
}
