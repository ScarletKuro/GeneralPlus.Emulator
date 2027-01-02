// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Devices.Profiles;

/// <summary>
/// A validated set of device profiles with unique IDs and ROM fingerprints
/// and one default per family, and those the player imported.
/// </summary>
public sealed partial class DeviceProfileCatalog
{
    private static readonly SortedDictionary<string, ChipFamily> Families = new(StringComparer.Ordinal)
    {
        ["gpl951xx"] = ChipFamily.Gpl951xx,
        ["gpl162xx"] = ChipFamily.Gpl162xx
    };

    private static readonly CartridgeHeader ParallelRom = new(ChipFamily.Gpl162xx, CartridgeFormat.Rom);

    // Each profile's file, by ID.
    private readonly Dictionary<string, string> _texts;

    /// <summary>The loaded profiles, ordered by file or source name, then the imported ones.</summary>
    public IReadOnlyList<HandheldControls> Profiles { get; }

    /// <summary>Initial selection before a cartridge is loaded: the GPL951xx default, or the only family's.</summary>
    public HandheldControls Fallback { get; }

    private DeviceProfileCatalog(List<HandheldControls> profiles, Dictionary<string, string> texts)
    {
        Profiles = profiles.AsReadOnly();
        _texts = texts;
        Fallback = profiles.Where(profile => profile.Definition.IsDefault && !profile.Imported).MinBy(profile => profile.Family)!;
    }

    /// <summary>
    /// Profiles from JSON texts, for hosts without a file system, such as the
    /// browser frontend fetching them from its web root.
    /// </summary>
    public static DeviceProfileCatalog Load(IEnumerable<(string Name, string Json)> profiles)
    {
        IEnumerable<(string, Func<string>)> sources = profiles
            .OrderBy(profile => profile.Name, StringComparer.Ordinal)
            .Select(profile => (profile.Name, (Func<string>)(() => profile.Json)));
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
            .Select(file => (file.Name, (Func<string>)(() => ConfigurationJson.ReadText(file.Path))));
        return Load(sources, $"'{directory}'");
    }

    private static DeviceProfileCatalog Load(IEnumerable<(string Name, Func<string> Read)> sources, string set)
    {
        var profiles = new List<HandheldControls>();
        var texts = new Dictionary<string, string>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string name, Func<string> read) in sources)
        {
            try
            {
                string json = read();
                DeviceProfile profile = Parse(json);
                ChipFamily family = FamilyIn(name);
                profile.Validate(family);
                if (!ids.Add(profile.Id) || profile.RomSha1.Any(hash => !hashes.Add(hash)))
                {
                    throw new InvalidDataException("Duplicate profile id or ROM fingerprint.");
                }
                profiles.Add(new HandheldControls(profile, family));
                texts.Add(profile.Id, json);
            }
            catch (InvalidDataException exception)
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
        return new DeviceProfileCatalog(profiles, texts);
    }

    // The folder a profile's file is in names its chip family.
    private static ChipFamily FamilyIn(string name)
    {
        return name.Replace('\\', '/').Split('/') is [string folder, _] && Families.TryGetValue(folder, out ChipFamily family) ? family
            : throw new InvalidDataException($"Expected a profile in one of the family folders {string.Join(", ", Families.Keys)}.");
    }

    /// <summary>The profile a ROM runs with.</summary>
    /// <param name="game">The original dump.</param>
    /// <param name="selection">A profile ID, or "auto" for the one that lists the dump.</param>
    /// <exception cref="InvalidDataException">No profile lists the dump, or the chosen one is for another kind of cartridge.</exception>
    public HandheldControls Resolve(RomImage game, string selection)
    {
        if (selection.Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            return Match(RomIdentity.Of(game)) ?? throw new InvalidDataException("No device profile lists this ROM. Choose the device it is from.");
        }
        HandheldControls controls = Profiles.FirstOrDefault(profile => profile.Id.Equals(selection, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"Unknown device profile '{selection}'. Available: {string.Join(", ", Profiles.Select(profile => profile.Id))}");
        if (CartridgeFile.DetectHeader(game.Contents) is { } header && !controls.Takes(header))
        {
            throw new InvalidDataException($"The profile {controls.Name} does not match the cartridge header.");
        }
        return controls;
    }

    /// <summary>
    /// The profile a developer tool runs a ROM with: as <see cref="Resolve"/>, but a dump no profile lists
    /// gets the default board for its chip and storage, or else the first such board, so that unsupported
    /// games can be looked at. Players choose the device themselves.
    /// </summary>
    /// <param name="game">The original dump.</param>
    /// <param name="selection">A profile ID, or "auto".</param>
    /// <param name="hasBootRom">Whether the reference BIOS starts it.</param>
    public HandheldControls ResolveOrDefault(RomImage game, string selection, bool hasBootRom = false)
    {
        if (!selection.Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            return Resolve(game, selection);
        }
        var identity = RomIdentity.Of(game);
        if (Match(identity) is { } match)
        {
            return match;
        }
        if (identity.Header is { } header)
        {
            return UsualBoard(header)
                ?? throw new InvalidDataException($"No profile is installed for {header.Family} {header.Format} cartridges.");
        }
        // Without a header, a dump the BIOS does not start can only be a parallel ROM, if it could start.
        HandheldControls? romBoard = !hasBootRom && identity.StartsAsParallelRom ? UsualBoard(ParallelRom) : null;
        return romBoard ?? Fallback;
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
            ?? (Match(RomIdentity.Of(game)) ?? Fallback).Family;
        return family == ChipFamily.Gpl951xx;
    }

    /// <summary>
    /// The profile that lists the dump, or null. An imported profile serves only a dump no installed
    /// profile lists. A fingerprint never overrides what the boot header shows.
    /// </summary>
    public HandheldControls? Match(RomIdentity game)
    {
        // Installed profiles come first in the list.
        return Profiles.FirstOrDefault(profile => (game.Header is null || profile.Takes(game.Header.Value))
            && profile.Definition.RomSha1.Contains(game.Sha1, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The profiles a dump could start with. Its boot header names the chip and storage. Without one it is a
    /// parallel ROM, if its vectors are valid, or a GPL951xx image that needs the reference BIOS.
    /// </summary>
    /// <param name="game">The original dump.</param>
    /// <param name="hasBootRom">Whether there is a reference BIOS.</param>
    public IEnumerable<HandheldControls> Candidates(RomIdentity game, bool hasBootRom)
    {
        return Profiles.Where(profile => game.Header is { } header ? profile.Takes(header)
            : (game.StartsAsParallelRom && profile.Takes(ParallelRom)) || (hasBootRom && profile.Family == ChipFamily.Gpl951xx));
    }

    // The default board for a kind of cartridge, or else the first.
    private HandheldControls? UsualBoard(CartridgeHeader cartridge)
    {
        return Profiles.Where(profile => !profile.Imported && profile.Takes(cartridge)).MaxBy(profile => profile.Definition.IsDefault);
    }
}
