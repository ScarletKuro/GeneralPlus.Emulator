// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Web.Emulation;

/// <summary>Fetches the device profiles from the web root's profiles folder.</summary>
/// <remarks>
/// They are returned as file names and JSON texts: the page builds its
/// catalog from them and hands the same texts to the emulation worker.
/// </remarks>
internal static class ProfileLoader
{
    public static async Task<(string Name, string Json)[]> LoadAsync(HttpClient http)
    {
        // A browser cannot list a directory; the build writes the file names to index.txt.
        string index = await http.GetStringAsync("profiles/index.txt");
        IEnumerable<Task<(string, string)>> downloads = index
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(name => name.Replace('\\', '/'))
            .Select(async name => (name, await http.GetStringAsync("profiles/" + name)));
        return await Task.WhenAll(downloads);
    }
}
