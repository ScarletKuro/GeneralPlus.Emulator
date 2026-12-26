// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Hosting;

/// <summary>
/// Keeps the running machine joined to the host's link while there is one. Belongs to the
/// thread that runs the machine.
/// </summary>
public sealed class MachineLink
{
    private IMachine? _machine;
    private ILinkTransport? _transport;

    /// <summary>The port joining the machine to the link, or null without a link.</summary>
    public ILinkPort? Port { get; private set; }

    /// <summary>Joins, rejoins or releases the machine after a change of game or link; call before each frame.</summary>
    /// <param name="machine">The running machine, if any.</param>
    /// <param name="profile">Its board's link, if it has one.</param>
    /// <param name="transport">The open link, if any.</param>
    public void Sync(IMachine? machine, LinkProfile? profile, ILinkTransport? transport)
    {
        bool current = transport is not null && profile is not null && _machine == machine && _transport == transport;
        if (Port is not null && !current)
        {
            Restart();
        }
        if (Port is null && transport is not null && machine is not null && profile is not null)
        {
            Port = LinkPortFactory.Create(machine, profile, transport);
            _machine = machine;
            _transport = transport;
        }
    }

    /// <summary>
    /// Releases the machine until the next <see cref="Sync"/>. Needed when its time restarts (cold
    /// boot, profile change): a port keeps signals scheduled against the old clock.
    /// </summary>
    public void Restart()
    {
        Port?.Dispose();
        Port = null;
        _machine = null;
        _transport = null;
    }
}
