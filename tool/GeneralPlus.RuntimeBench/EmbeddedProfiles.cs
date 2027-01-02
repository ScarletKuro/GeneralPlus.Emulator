// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.RuntimeBench;

/// <summary>The board profiles embedded in a tool at build time, as WebAssembly has no files beside it.</summary>
/// <remarks>
/// Also compiled against the devices library of an older revision, to compare speeds, so it uses only
/// what the last release has. That rules out the default boards of GeneralPlus.Diagnostics.
/// </remarks>
internal static class EmbeddedProfiles
{
    /// <summary>The board that lists a ROM, or else, with a warning, the default one for its chip and storage.</summary>
    /// <exception cref="InvalidDataException">There is no board for such a cartridge.</exception>
    public static HandheldControls For(RomImage game)
    {
        var catalog = DeviceProfileCatalog.Load(Names("profile:").Select(name => (name["profile:".Length..], Read(name))).ToList());
        try
        {
            return catalog.Resolve(game, "auto");
        }
        catch (InvalidDataException)
        {
            HandheldControls board = DefaultBoard(catalog, game);
            Console.Error.WriteLine($"Warning: no device profile lists this ROM. It runs on the default board, {board.Name}.");
            return board;
        }
    }

    private static HandheldControls DefaultBoard(DeviceProfileCatalog catalog, RomImage game)
    {
        using JsonDocument boards = JsonDocument.Parse(Read("default-boards.json"));
        // A dump without a header fits every board, so the order decides: a parallel ROM if it could start as one.
        string[] kinds = ["Gpl951xx/Spi", "Gpl162xx/Nand", "Gpl162xx/Spi"];
        foreach (string kind in Gpl162xx.CanStartFrom(game.Contents) ? ["Gpl162xx/Rom", .. kinds] : kinds)
        {
            string id = boards.RootElement.GetProperty(kind).GetString()!;
            if (catalog.Profiles.All(profile => profile.Id != id))
            {
                continue;
            }
            try
            {
                return catalog.Resolve(game, id);
            }
            catch (InvalidDataException)
            {
                // The header names another chip or storage.
            }
        }
        throw new InvalidDataException("No device profile lists this ROM, and there is no default board for such a cartridge.");
    }

    private static IEnumerable<string> Names(string prefix)
    {
        return typeof(EmbeddedProfiles).Assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(prefix, StringComparison.Ordinal));
    }

    private static string Read(string name)
    {
        using Stream stream = typeof(EmbeddedProfiles).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidDataException($"Embedded resource '{name}' is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
