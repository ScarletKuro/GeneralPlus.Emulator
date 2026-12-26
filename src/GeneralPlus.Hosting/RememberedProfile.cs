// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Hosting;

/// <summary>The device profile to open a ROM with, from the choice a frontend stored for it.</summary>
/// <param name="Selection">The profile's id, or "auto".</param>
/// <param name="Notice">What to tell the player when their earlier choice no longer applies, or null.</param>
/// <param name="Outdated">Whether the stored choice should be replaced by automatic selection.</param>
public sealed record RememberedProfile(string Selection, string? Notice = null, bool Outdated = false)
{
    // Marks a choice made although the ROM was recognised, which stays in force.
    private const string OverridePrefix = "override:";

    /// <summary>
    /// The profile for <paramref name="rom"/>. A choice made while the ROM was not
    /// recognised was a stand-in: it gives way once a profile lists the ROM.
    /// </summary>
    public static RememberedProfile Recall(string? stored, DeviceProfileCatalog catalog, ReadOnlySpan<byte> rom, RomFingerprint? fingerprint = null)
    {
        bool overrides = stored?.StartsWith(OverridePrefix, StringComparison.Ordinal) == true;
        string? id = overrides ? stored![OverridePrefix.Length..] : stored;
        if (catalog.Profiles.All(profile => profile.Id != id))
        {
            return new RememberedProfile("auto");
        }
        if (!overrides && catalog.Identify(rom, out bool matched, fingerprint: fingerprint) is { } own && matched)
        {
            string? notice = own.Id == id ? null : $"This game now has its own device profile: {own.Name}.";
            return new RememberedProfile("auto", notice, Outdated: true);
        }
        return new RememberedProfile(id!);
    }

    /// <summary>What to store for the profile <paramref name="client"/> now uses.</summary>
    public static string Store(EmulatorClient client)
    {
        return client.ProfileSelection != "auto" && client.AutomaticProfileMatched
            ? OverridePrefix + client.ProfileSelection
            : client.ProfileSelection;
    }
}
