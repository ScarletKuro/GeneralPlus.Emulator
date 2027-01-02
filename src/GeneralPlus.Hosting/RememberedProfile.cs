// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Hosting;

/// <summary>The device profile to open a ROM with, from the choice a frontend stored for it.</summary>
/// <param name="Selection">The profile's id, "auto" when a profile lists the ROM, or null to ask the player.</param>
/// <param name="Notice">What to tell the player when their earlier choice no longer applies, or null.</param>
/// <param name="Replacement">What to store in place of the earlier choice, or null to leave it.</param>
public sealed record RememberedProfile(string? Selection, string? Notice = null, string? Replacement = null)
{
    // Marks a choice made although the ROM was recognised, which stays in force.
    private const string OverridePrefix = "override:";

    /// <summary>
    /// The profile for <paramref name="rom"/>. A choice made while the ROM was not
    /// recognised was a stand-in: it gives way once a profile lists the ROM.
    /// </summary>
    public static RememberedProfile Recall(string? stored, DeviceProfileCatalog catalog, RomImage rom)
    {
        bool overrides = stored?.StartsWith(OverridePrefix, StringComparison.Ordinal) == true;
        string? id = overrides ? stored![OverridePrefix.Length..] : stored;
        var identity = RomIdentity.Of(rom);
        bool known = catalog.Profiles.Any(profile => profile.Id == id && (identity.Header is not { } header || profile.Takes(header)));
        if ((!overrides || !known) && catalog.Match(identity) is { } own)
        {
            string? notice = known && own.Id != id ? $"This game now has its own device profile: {own.Name}." : null;
            // An imported one is stored although it is automatic, to tell the player when an installed one takes over.
            string? replacement = own.Imported ? own.Id : known ? "auto" : null;
            return new RememberedProfile("auto", notice, replacement == id ? null : replacement);
        }
        return new RememberedProfile(known ? id : null);
    }

    /// <summary>The profile for a ROM the player has just chosen or imported <paramref name="chosen"/> for.</summary>
    public static RememberedProfile Choose(string chosen, DeviceProfileCatalog catalog, RomImage rom)
    {
        bool overrides = catalog.Match(RomIdentity.Of(rom)) is { } own && own.Id != chosen;
        return new RememberedProfile(chosen, Replacement: overrides ? OverridePrefix + chosen : chosen);
    }

    /// <summary>What to store when the player chooses a profile for the game <paramref name="client"/> has open.</summary>
    public static string Store(EmulatorClient client, string selection)
    {
        // Choosing what is automatic anyway overrides nothing.
        bool overrides = selection != "auto" && client.AutomaticControls is { } own && selection != own.Id;
        return overrides ? OverridePrefix + selection : selection;
    }
}
