// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Hosting;

/// <summary>The ways a host can link the running device with another.</summary>
[Flags]
public enum LinkMethods
{
    /// <summary>The device cannot be linked here.</summary>
    None = 0,

    /// <summary>With a device nearby: over Bluetooth on Android and the local network on desktop.</summary>
    Nearby = 1,

    /// <summary>With a device anywhere, by codes the players send each other.</summary>
    Internet = 2
}
