// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices.Tests;

/// <summary>The repository's device profiles, copied beside the tests.</summary>
internal static class TestProfiles
{
    public static DeviceProfileCatalog Catalog { get; } = DeviceProfileCatalog.LoadDirectory(Path.Combine(AppContext.BaseDirectory, "profiles"));
}
