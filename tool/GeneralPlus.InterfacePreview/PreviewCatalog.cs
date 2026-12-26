// SPDX-License-Identifier: GPL-2.0-or-later
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.InterfacePreview;

/// <summary>
/// The repository's profiles, each of which also accepts a stand-in for its game: the
/// profile's id as bytes. Opening one selects the profile as the real game would.
/// </summary>
internal static class PreviewCatalog
{
    public static byte[] GameFor(string profile) => Encoding.UTF8.GetBytes(profile);

    public static DeviceProfileCatalog Load(string directory)
    {
        return DeviceProfileCatalog.Load(Directory.EnumerateFiles(directory, "*.json", SearchOption.AllDirectories)
            .Select(path => (Path.GetRelativePath(directory, path), AcceptStandIn(File.ReadAllText(path)))));
    }

    private static string AcceptStandIn(string json)
    {
        JsonNode profile = JsonNode.Parse(json) ?? throw new InvalidDataException("An empty profile.");
        string id = profile["id"]?.GetValue<string>() ?? throw new InvalidDataException("A profile without an id.");
        if (profile["romSha1"] is not JsonArray games)
        {
            profile["romSha1"] = games = [];
        }
        games.Add((JsonNode)Convert.ToHexString(SHA1.HashData(GameFor(id))));
        return profile.ToJsonString();
    }
}
