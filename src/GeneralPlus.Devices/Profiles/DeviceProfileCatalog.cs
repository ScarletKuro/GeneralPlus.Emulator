// SPDX-License-Identifier: GPL-2.0-or-later
using System.Security.Cryptography;
using System.Text.Json;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Devices.Profiles;

/// <summary>
/// A validated set of device profiles with unique IDs and ROM fingerprints
/// and one default per family.
/// </summary>
public sealed class DeviceProfileCatalog
{
    private static readonly Lazy<DeviceProfileCatalog> DefaultCatalog = new(() =>
        LoadDirectory(Path.Combine(AppContext.BaseDirectory, "profiles")));

    /// <summary>The profiles directory beside the application.</summary>
    public static DeviceProfileCatalog Default => DefaultCatalog.Value;
    /// <summary>The loaded profiles, ordered by file or source name.</summary>
    public IReadOnlyList<HandheldControls> Profiles { get; }
    private readonly Dictionary<CartridgeFormat, HandheldControls> _defaults;

    /// <summary>Initial selection before a cartridge is loaded.</summary>
    public HandheldControls Fallback => _defaults.GetValueOrDefault(CartridgeFormat.Spi) ?? _defaults.Values.First();

    private DeviceProfileCatalog(List<HandheldControls> profiles)
    {
        Profiles = profiles.AsReadOnly();
        _defaults = profiles.Where(profile => profile.Definition.IsDefault).ToDictionary(profile => profile.Format);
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
        var sources = Directory.EnumerateDirectories(directory)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.json"))
            .Order(StringComparer.Ordinal)
            .Select(path => (Path.GetRelativePath(directory, path), (Func<DeviceProfile>)(() =>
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
                CartridgeFormat format = name.Replace('\\', '/').Split('/') switch
                {
                    ["gpl951xx", _] => CartridgeFormat.Spi,
                    ["gpl162xx", _] => CartridgeFormat.Nand,
                    _ => throw new InvalidDataException("Expected a profile in gpl951xx/ or gpl162xx/.")
                };
                profile.Validate(format);
                if (!ids.Add(profile.Id) || profile.RomSha1.Any(hash => !hashes.Add(hash)))
                {
                    throw new InvalidDataException("Duplicate profile id or ROM fingerprint.");
                }
                profiles.Add(new HandheldControls(profile, format));
            }
            catch (Exception exception) when (exception is JsonException or InvalidDataException)
            {
                throw new InvalidDataException($"Invalid profile '{name}': {exception.Message}", exception);
            }
        }
        if (profiles.Count == 0 || profiles.GroupBy(profile => profile.Format)
            .Any(group => group.Count(profile => profile.Definition.IsDefault) != 1))
        {
            throw new InvalidDataException($"Exactly one profile per family in {set} must set isDefault to true.");
        }
        return new DeviceProfileCatalog(profiles);
    }

    /// <summary>Resolve controls within the family identified by the boot header.</summary>
    public HandheldControls Resolve(ReadOnlySpan<byte> game, string selection)
    {
        if (selection.Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            return Identify(game, out _);
        }
        HandheldControls controls = Profiles.FirstOrDefault(profile => profile.Id.Equals(selection, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"Unknown device profile '{selection}'. Available: {string.Join(", ", Profiles.Select(profile => profile.Id))}");
        if (CartridgeFile.DetectFormat(game) is { } format && controls.Format != format)
        {
            throw new InvalidDataException($"Profile '{selection}' does not match the cartridge header.");
        }
        return controls;
    }

    /// <summary>Choose matching wiring or the family's default. A fingerprint never selects a loader.</summary>
    public HandheldControls Identify(ReadOnlySpan<byte> game, out bool matched)
    {
        CartridgeFormat format = CartridgeFile.DetectFormat(game) ?? Fallback.Format;
        if (!_defaults.TryGetValue(format, out HandheldControls? fallback))
        {
            throw new InvalidDataException($"No profiles are installed for {format} cartridges.");
        }
        string hash = Convert.ToHexString(SHA1.HashData(game));
        HandheldControls? match = Profiles.FirstOrDefault(profile => profile.Format == format
            && profile.Definition.RomSha1.Contains(hash, StringComparer.OrdinalIgnoreCase));
        matched = match is not null;
        return match ?? fallback;
    }
}
