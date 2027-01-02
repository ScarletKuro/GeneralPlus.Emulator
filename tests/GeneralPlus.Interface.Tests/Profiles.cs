// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Interface.Tests;

/// <summary>The repository's device profiles, copied beside the tests.</summary>
internal static class Profiles
{
    /// <summary>A plain board with three buttons.</summary>
    public const string Board = "chiikawa";

    /// <summary>Another board the plain one's game can switch to.</summary>
    public static HandheldControls Alternate()
    {
        DeviceProfileCatalog catalog = Catalog();
        HandheldControls board = catalog.Profiles.First(item => item.Id == Board);
        return catalog.Profiles.First(item => item != board
            && board.CanSwitchTo(item) && item.CardSlot is null);
    }

    public static DeviceProfileCatalog Catalog()
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "profiles");
        return DeviceProfileCatalog.LoadDirectory(directory);
    }
}
