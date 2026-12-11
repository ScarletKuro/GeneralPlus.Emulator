// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Interface.Tests;

/// <summary>The repository's device profiles, copied beside the tests.</summary>
internal static class Profiles
{
    public static DeviceProfileCatalog Catalog()
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "profiles");
        return DeviceProfileCatalog.Load(Directory.GetFiles(directory, "*.json")
            .Select(path => (Path.GetFileName(path), File.ReadAllText(path))));
    }
}
