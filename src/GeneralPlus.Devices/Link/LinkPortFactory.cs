// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices;

/// <summary>Chooses the port for the way a device links.</summary>
public static class LinkPortFactory
{
    /// <summary>Connects a machine to a transport, or returns null when the machine cannot link that way.</summary>
    public static ILinkPort? Create(IMachine machine, LinkProfile profile, ILinkTransport transport)
    {
        return (profile.Infrared, machine) switch
        {
            (not null, IInfraredMachine infrared) => new InfraredLinkPort(infrared, transport),
            (null, Gpl951xx chip) => new SoundLinkPort(chip, profile, transport),
            _ => null
        };
    }
}
