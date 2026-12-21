// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.External;

namespace GeneralPlus.Devices.Profiles;

/// <summary>Port D pins connected to a 1 KiB serial EEPROM.</summary>
public sealed record EepromProfile
{
    /// <summary>Clock bit on port D.</summary>
    public required int Clock { get; init; }

    /// <summary>Bidirectional data bit on port D.</summary>
    public required int Data { get; init; }

    /// <summary>Resolve the open-drain pins when firmware changes the latch or direction.</summary>
    public Func<ushort, ushort, ushort> Connect(Ft24c08a device)
    {
        int clock = 1 << Clock;
        int data = 1 << Data;
        return (latch, direction) =>
        {
            int levels = latch | ~direction;
            bool high = device.Update((levels & clock) != 0, (levels & data) != 0);
            return (ushort)((latch & direction & ~data) | (high ? data : 0));
        };
    }
}
