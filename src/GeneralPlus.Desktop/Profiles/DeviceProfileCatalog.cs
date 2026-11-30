// SPDX-License-Identifier: GPL-2.0-or-later
using System.Security.Cryptography;
using System.Text.Json;

namespace GeneralPlus.Desktop;

internal sealed class DeviceProfileCatalog
{
    private static readonly Lazy<DeviceProfileCatalog> DefaultCatalog = new(() =>
        LoadDirectory(Path.Combine(AppContext.BaseDirectory, "profiles")));
    public static DeviceProfileCatalog Default => DefaultCatalog.Value;
    public IReadOnlyList<HandheldControls> Profiles { get; }
    public HandheldControls Fallback { get; }

    private DeviceProfileCatalog(List<HandheldControls> profiles)
    {
        Profiles = profiles.AsReadOnly();
        Fallback = profiles.Single(profile => profile.Definition.IsDefault);
    }

    public static DeviceProfileCatalog LoadDirectory(string directory)
    {
        if (!Directory.Exists(directory))
        {
            throw new InvalidDataException($"Device profile directory does not exist: {directory}");
        }
        var profiles = new List<HandheldControls>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in Directory.EnumerateFiles(directory, "*.json").Order(StringComparer.Ordinal))
        {
            try
            {
                DeviceProfile profile = ConfigurationJson.Read<DeviceProfile>(path);
                profile.Validate();
                if (!ids.Add(profile.Id) || profile.RomSha1.Any(hash => !hashes.Add(hash)))
                {
                    throw new InvalidDataException("Duplicate profile id or ROM fingerprint.");
                }
                profiles.Add(new HandheldControls(profile));
            }
            catch (Exception exception) when (exception is JsonException or InvalidDataException)
            {
                throw new InvalidDataException($"Invalid profile '{path}': {exception.Message}", exception);
            }
        }
        if (profiles.Count(profile => profile.Definition.IsDefault) != 1)
        {
            throw new InvalidDataException($"Exactly one profile in '{directory}' must set isDefault to true.");
        }
        return new DeviceProfileCatalog(profiles);
    }

    public HandheldControls Resolve(ReadOnlySpan<byte> game, string selection)
    {
        if (!selection.Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            return Profiles.FirstOrDefault(profile => profile.Id.Equals(selection, StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException($"Unknown device profile '{selection}'. Available: {string.Join(", ", Profiles.Select(profile => profile.Id))}");
        }
        string hash = Convert.ToHexString(SHA1.HashData(game));
        return Profiles.FirstOrDefault(profile => profile.Definition.RomSha1.Contains(hash, StringComparer.OrdinalIgnoreCase))
            ?? Fallback;
    }
}
