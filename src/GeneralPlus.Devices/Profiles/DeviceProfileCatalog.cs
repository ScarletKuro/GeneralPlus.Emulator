// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json;
using GeneralPlus.Core.Chips;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Devices.Profiles;

/// <summary>
/// A validated set of device profiles with unique IDs and ROM fingerprints
/// and one default per family.
/// </summary>
public sealed class DeviceProfileCatalog
{
    private static readonly SortedDictionary<string, ChipFamily> Families = new(StringComparer.Ordinal)
    {
        ["gpl951xx"] = ChipFamily.Gpl951xx,
        ["gpl162xx"] = ChipFamily.Gpl162xx
    };

    /// <summary>The loaded profiles, ordered by file or source name.</summary>
    public IReadOnlyList<HandheldControls> Profiles { get; }

    /// <summary>Initial selection before a cartridge is loaded: the GPL951xx default, or the only family's.</summary>
    public HandheldControls Fallback { get; }

    private DeviceProfileCatalog(List<HandheldControls> profiles)
    {
        Profiles = profiles.AsReadOnly();
        Fallback = profiles.Where(profile => profile.Definition.IsDefault).MinBy(profile => profile.Family)!;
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

    /// <summary>
    /// Profiles from a directory, such as a user's own set: the JSON files in
    /// its family folders, or GPL951xx profiles directly in a directory without
    /// family folders. Other folders are ignored.
    /// </summary>
    public static DeviceProfileCatalog LoadDirectory(string directory)
    {
        if (!Directory.Exists(directory))
        {
            throw new InvalidDataException($"Device profile directory does not exist: {directory}");
        }
        string[] families = Families.Keys.Where(family => Directory.Exists(Path.Combine(directory, family))).ToArray();
        IEnumerable<(string Name, string Path)> files = families.Length == 0
            ? Directory.EnumerateFiles(directory, "*.json").Select(path => ($"gpl951xx/{Path.GetFileName(path)}", path))
            : families.SelectMany(family => Directory.EnumerateFiles(Path.Combine(directory, family), "*.json")
                .Select(path => ($"{family}/{Path.GetFileName(path)}", path)));
        var sources = files
            .OrderBy(file => file.Name, StringComparer.Ordinal)
            .Select(file => (file.Name, (Func<DeviceProfile>)(() =>
                ConfigurationJson.Read(file.Path, DeviceProfileJsonContext.Default.DeviceProfile))));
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
                if (name.Replace('\\', '/').Split('/') is not [string folder, _] || !Families.TryGetValue(folder, out ChipFamily family))
                {
                    throw new InvalidDataException($"Expected a profile in one of the family folders {string.Join(", ", Families.Keys)}.");
                }
                profile.Validate(family);
                if (!ids.Add(profile.Id) || profile.RomSha1.Any(hash => !hashes.Add(hash)))
                {
                    throw new InvalidDataException("Duplicate profile id or ROM fingerprint.");
                }
                profiles.Add(new HandheldControls(profile, family));
            }
            catch (Exception exception) when (exception is JsonException or InvalidDataException)
            {
                throw new InvalidDataException($"Invalid profile '{name}': {exception.Message}", exception);
            }
        }
        if (profiles.Count == 0)
        {
            throw new InvalidDataException($"No device profiles in {set}. Expected JSON files in {string.Join(" or ", Families.Keys)}.");
        }
        foreach (IGrouping<ChipFamily, HandheldControls> family in profiles.GroupBy(profile => profile.Family))
        {
            HandheldControls[] defaults = [.. family.Where(profile => profile.Definition.IsDefault)];
            if (defaults.Length == 0 || defaults.DistinctBy(profile => profile.Cartridge).Count() != defaults.Length)
            {
                throw new InvalidDataException(
                    $"Exactly one {family.Key} profile in {set} must set isDefault to true, or one for each cartridge type.");
            }
        }
        return new DeviceProfileCatalog(profiles);
    }

    /// <summary>Resolve controls for the cartridge type identified by the boot header.</summary>
    /// <param name="game">The original dump.</param>
    /// <param name="selection">A profile ID, or "auto" to identify the board.</param>
    /// <param name="hasBootRom">Whether the reference BIOS starts it.</param>
    public HandheldControls Resolve(RomImage game, string selection, bool hasBootRom = false)
    {
        if (selection.Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            return Identify(game, out _, hasBootRom);
        }
        HandheldControls controls = Profiles.FirstOrDefault(profile => profile.Id.Equals(selection, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"Unknown device profile '{selection}'. Available: {string.Join(", ", Profiles.Select(profile => profile.Id))}");
        if (CartridgeFile.DetectHeader(game.Contents) is { } header && !controls.Takes(header))
        {
            throw new InvalidDataException($"Profile '{selection}' does not match the cartridge header.");
        }
        return controls;
    }

    /// <summary>
    /// Whether a cartridge can start from the reference BIOS, as only GPL951xx
    /// images do. The header decides, then the selected profile, then the
    /// fingerprint; an unknown image without a header is taken for one.
    /// </summary>
    public bool AcceptsBootRom(RomImage game, string selection)
    {
        ChipFamily family = CartridgeFile.DetectHeader(game.Contents)?.Family
            ?? Profiles.FirstOrDefault(profile => profile.Id.Equals(selection, StringComparison.OrdinalIgnoreCase))?.Family
            ?? Identify(game, out _, hasBootRom: true).Family;
        return family == ChipFamily.Gpl951xx;
    }

    /// <summary>
    /// Choose the board matching the dump, or the default board for its chip and
    /// storage, or else the first such board. A fingerprint never overrides what the
    /// boot header shows. Without a header and an equal fingerprint, a dump the BIOS
    /// does not start can only be a parallel ROM, if it could start.
    /// </summary>
    /// <param name="game">The original dump.</param>
    /// <param name="matched">Whether a profile lists the dump.</param>
    /// <param name="hasBootRom">Whether the reference BIOS starts it.</param>
    public HandheldControls Identify(RomImage game, out bool matched, bool hasBootRom = false)
    {
        CartridgeHeader? detected = CartridgeFile.DetectHeader(game.Contents);
        HandheldControls? match = Profiles.FirstOrDefault(profile => (detected is null || profile.Takes(detected.Value))
            && profile.Definition.RomSha1.Contains(game.Fingerprint.Sha1, StringComparer.OrdinalIgnoreCase));
        matched = match is not null;
        if (match is not null)
        {
            return match;
        }
        if (detected is { } header)
        {
            return UsualBoard(header)
                ?? throw new InvalidDataException($"No profile is installed for {header.Family} {header.Format} cartridges.");
        }
        HandheldControls? romBoard = !hasBootRom && Gpl162xx.CanStartFrom(game.Contents)
            ? UsualBoard(new CartridgeHeader(ChipFamily.Gpl162xx, CartridgeFormat.Rom)) : null;
        return romBoard ?? Fallback;
    }

    // The default board for a kind of cartridge, or else the first.
    private HandheldControls? UsualBoard(CartridgeHeader cartridge)
    {
        return Profiles.Where(profile => profile.Takes(cartridge)).MaxBy(profile => profile.Definition.IsDefault);
    }
}
