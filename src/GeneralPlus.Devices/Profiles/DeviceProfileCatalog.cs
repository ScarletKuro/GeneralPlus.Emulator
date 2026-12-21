// SPDX-License-Identifier: GPL-2.0-or-later
using System.Security.Cryptography;
using System.Text.Json;

namespace GeneralPlus.Devices.Profiles;

/// <summary>
/// A validated set of device profiles with unique IDs and ROM fingerprints,
/// exactly one of them marked as the default.
/// </summary>
public sealed class DeviceProfileCatalog
{
    private static readonly Lazy<DeviceProfileCatalog> DefaultCatalog = new(() =>
        LoadDirectory(Path.Combine(AppContext.BaseDirectory, "profiles")));

    /// <summary>The profiles directory beside the application.</summary>
    public static DeviceProfileCatalog Default => DefaultCatalog.Value;
    /// <summary>The loaded profiles, ordered by file or source name.</summary>
    public IReadOnlyList<HandheldControls> Profiles { get; }
    /// <summary>The profile marked <c>isDefault</c>, used when automatic selection finds no fingerprint match.</summary>
    public HandheldControls Fallback { get; }

    private DeviceProfileCatalog(List<HandheldControls> profiles)
    {
        Profiles = profiles.AsReadOnly();
        Fallback = profiles.Single(profile => profile.Definition.IsDefault);
    }

    /// <summary>
    /// Profiles from JSON texts, for hosts without a file system, such as the
    /// browser frontend fetching them from its web root.
    /// </summary>
    public static DeviceProfileCatalog Load(IEnumerable<(string Name, string Json)> profiles)
    {
        IEnumerable<(string, Func<DeviceProfile>)> sources = profiles
            .OrderBy(profile => profile.Name, StringComparer.Ordinal)
            .Select(profile => (profile.Name, (Func<DeviceProfile>)(() =>
                ConfigurationJson.Parse(profile.Json, DeviceProfileJsonContext.Default.DeviceProfile))));
        return Load(sources, "the profile set");
    }

    /// <summary>Profiles from the JSON files of a directory, such as a user's own set.</summary>
    public static DeviceProfileCatalog LoadDirectory(string directory)
    {
        if (!Directory.Exists(directory))
        {
            throw new InvalidDataException($"Device profile directory does not exist: {directory}");
        }
        IEnumerable<(string, Func<DeviceProfile>)> sources = Directory.EnumerateFiles(directory, "*.json")
            .Order(StringComparer.Ordinal)
            .Select(path => (path, (Func<DeviceProfile>)(() =>
                ConfigurationJson.Read(path, DeviceProfileJsonContext.Default.DeviceProfile))));
        return Load(sources, $"'{directory}'");
    }

    private static DeviceProfileCatalog Load(IEnumerable<(string Name, Func<DeviceProfile> Read)> sources, string set)
    {
        var profiles = new List<HandheldControls>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string name, Func<DeviceProfile> read) in sources)
        {
            try
            {
                DeviceProfile profile = read();
                profile.Validate();
                if (!ids.Add(profile.Id) || profile.RomSha1.Any(hash => !hashes.Add(hash)))
                {
                    throw new InvalidDataException("Duplicate profile id or ROM fingerprint.");
                }
                profiles.Add(new HandheldControls(profile));
            }
            catch (Exception exception) when (exception is JsonException or InvalidDataException)
            {
                throw new InvalidDataException($"Invalid profile '{name}': {exception.Message}", exception);
            }
        }
        if (profiles.Count(profile => profile.Definition.IsDefault) != 1)
        {
            throw new InvalidDataException($"Exactly one profile in {set} must set isDefault to true.");
        }
        return new DeviceProfileCatalog(profiles);
    }

    /// <summary>
    /// Selects a profile by ID, or for <c>auto</c> by the SHA1 of the complete
    /// ROM image, falling back to <see cref="Fallback"/>.
    /// </summary>
    /// <param name="game">The complete ROM image.</param>
    /// <param name="selection">A case-insensitive profile ID, or <c>auto</c>.</param>
    /// <returns>The selected profile.</returns>
    /// <exception cref="ArgumentException">No profile has the given ID.</exception>
    public HandheldControls Resolve(ReadOnlySpan<byte> game, string selection)
    {
        if (!selection.Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            return Profiles.FirstOrDefault(profile => profile.Id.Equals(selection, StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException($"Unknown device profile '{selection}'. Available: {string.Join(", ", Profiles.Select(profile => profile.Id))}");
        }
        return Identify(game) ?? Fallback;
    }

    /// <summary>Returns the profile matching the complete dump, or null for an unknown cartridge.</summary>
    public HandheldControls? Identify(ReadOnlySpan<byte> game)
    {
        string hash = Convert.ToHexString(SHA1.HashData(game));
        return Profiles.FirstOrDefault(profile => profile.Definition.RomSha1.Contains(hash, StringComparer.OrdinalIgnoreCase));
    }
}
