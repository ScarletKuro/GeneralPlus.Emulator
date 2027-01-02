// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json;
using GeneralPlus.Core.Chips;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Devices.Profiles;

// Profiles the player imported. They stand beside the installed ones, also with the same ID, and never
// hide or replace one: an installed profile may be corrected later.
public sealed partial class DeviceProfileCatalog
{
    // No installed profile's ID has a colon.
    private const string ImportPrefix = "imported:";

    /// <summary>
    /// The catalog with a profile the player imports, which takes the place of an earlier import
    /// with the same ID for the same chip family. Importing the same file again changes nothing.
    /// </summary>
    /// <param name="json">The profile's file.</param>
    /// <param name="game">The chip family of the game it is imported for, if known: a profile does not always show its own.</param>
    /// <param name="imported">The new profile.</param>
    /// <exception cref="InvalidDataException">The file is no valid profile.</exception>
    public DeviceProfileCatalog WithImport(string json, ChipFamily? game, out HandheldControls imported)
    {
        DeviceProfile profile = Parse(json);
        ChipFamily family = FamilyOf(profile, game);
        string id = $"{ImportPrefix}{FolderOf(family)}/{profile.Id.ToLowerInvariant()}";
        imported = Unchanged(id, json) ?? new HandheldControls(profile, family, id);
        return With(imported, json);
    }

    /// <summary>
    /// The catalog with these imports in place of its own. One that is no longer valid is left out. One
    /// this catalog has with the same file stays the same object, so that a game running with it goes on.
    /// </summary>
    /// <param name="stored">Their names, as <see cref="ImportName"/> gives them, and files.</param>
    /// <param name="problem">Why the first one left out is not used, for the player to read, or null.</param>
    public DeviceProfileCatalog WithStoredImports(IEnumerable<(string Name, string Json)> stored, out string? problem)
    {
        var catalog = new DeviceProfileCatalog([.. Profiles.Where(profile => !profile.Imported)], _texts);
        problem = null;
        foreach ((string name, string json) in stored)
        {
            try
            {
                catalog = catalog.With(Unchanged(ImportPrefix + name, json) ?? Stored(name, json), json);
            }
            catch (InvalidDataException exception)
            {
                problem ??= $"The imported profile {name} is not used: {exception.Message}";
            }
        }
        return catalog;
    }

    // The apps compare these objects to tell whether choosing a profile changes the running game's board.
    private HandheldControls? Unchanged(string id, string json)
    {
        return Profiles.FirstOrDefault(profile => profile.Id == id && TextOf(id) == json);
    }

    private static HandheldControls Stored(string name, string json)
    {
        DeviceProfile profile = Parse(json);
        ChipFamily family = FamilyIn(name);
        profile.Validate(family);
        return new HandheldControls(profile, family, ImportPrefix + name);
    }

    /// <summary>The catalog without an imported profile.</summary>
    public DeviceProfileCatalog WithoutImport(string id)
    {
        return new DeviceProfileCatalog([.. Profiles.Where(profile => !profile.Imported || profile.Id != id)], _texts);
    }

    /// <summary>Whether an ID is an imported profile's.</summary>
    public static bool IsImport(string id) => id.StartsWith(ImportPrefix, StringComparison.Ordinal);

    /// <summary>The name to store an imported profile under: its family's folder and its ID.</summary>
    public static string ImportName(string id)
    {
        return IsImport(id) ? id[ImportPrefix.Length..]
            : throw new ArgumentException($"'{id}' is not an imported profile.", nameof(id));
    }

    /// <summary>The imported profiles as <see cref="WithStoredImports"/> takes them.</summary>
    public IEnumerable<(string Name, string Json)> Imports()
    {
        return Profiles.Where(profile => profile.Imported).Select(profile => (ImportName(profile.Id), TextOf(profile.Id)));
    }

    /// <summary>A profile's file as it was loaded, for the player to keep a copy.</summary>
    public string TextOf(string id) => _texts[id];

    private DeviceProfileCatalog With(HandheldControls imported, string json)
    {
        // In the order of their IDs: which of two that list the same ROM is automatic must not depend on when they came.
        IEnumerable<HandheldControls> imports = Profiles.Where(profile => profile.Imported && profile.Id != imported.Id)
            .Append(imported).OrderBy(profile => profile.Id, StringComparer.Ordinal);
        return new DeviceProfileCatalog([.. Profiles.Where(profile => !profile.Imported), .. imports],
            new Dictionary<string, string>(_texts) { [imported.Id] = json });
    }

    private static DeviceProfile Parse(string json)
    {
        try
        {
            return ConfigurationJson.Parse(json, DeviceProfileJsonContext.Default.DeviceProfile);
        }
        catch (JsonException exception)
        {
            // The parser counts lines from 0 and adds its own position, which reads worse.
            string reason = exception.Message.Split(" Path:")[0].Split(" LineNumber:")[0];
            throw new InvalidDataException(exception.LineNumber is { } line ? $"Line {line + 1}: {reason}" : reason, exception);
        }
    }

    // The cartridge names the family except for SPI flash, which both have: then it is the game's.
    private static ChipFamily FamilyOf(DeviceProfile profile, ChipFamily? game)
    {
        ChipFamily family = profile.Cartridge switch
        {
            null => ChipFamily.Gpl951xx,
            CartridgeFormat.Spi => game ?? ChipFamily.Gpl951xx,
            _ => ChipFamily.Gpl162xx
        };
        try
        {
            profile.Validate(family);
            return family;
        }
        catch (InvalidDataException) when (profile.Cartridge == CartridgeFormat.Spi)
        {
            ChipFamily other = family == ChipFamily.Gpl951xx ? ChipFamily.Gpl162xx : ChipFamily.Gpl951xx;
            if (IsValidFor(profile, other))
            {
                return other;
            }
            throw;
        }
    }

    private static bool IsValidFor(DeviceProfile profile, ChipFamily family)
    {
        try
        {
            profile.Validate(family);
            return true;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    private static string FolderOf(ChipFamily family) => Families.First(entry => entry.Value == family).Key;
}
