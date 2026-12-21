// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Interface.Tests;

/// <summary>The repository's device profiles, copied beside the tests.</summary>
internal static class Profiles
{
    public static HandheldControls Alternate()
    {
        DeviceProfileCatalog catalog = Catalog();
        return catalog.Profiles.First(item => item != catalog.Fallback
            && catalog.Fallback.CanSwitchTo(item) && item.CardSlot is null);
    }

    public static DeviceProfileCatalog Catalog()
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "profiles");
        return DeviceProfileCatalog.LoadDirectory(directory);
    }
}
