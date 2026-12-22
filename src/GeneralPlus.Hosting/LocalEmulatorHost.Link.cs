// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Hosting;

// Joins the running machine to another device over the host's transport.
public abstract partial class LocalEmulatorHost
{
    // Emulation thread only: the port joining the running machine to the transport.
    private LinkPort? _linkPort;
    private Gpl951xx? _linkMachine;
    private ILinkTransport? _linkPortTransport;
    private long _linkReported;

    /// <inheritdoc/>
    public virtual bool CanLink => false;

    /// <summary>The transport while another device is connected, or null; read before each frame.</summary>
    protected virtual ILinkTransport? ConnectedLink => null;

    /// <inheritdoc/>
    public virtual Task<LinkStatus> LinkAsync(LinkMode mode)
    {
        return Task.FromResult(LinkStatus.Unavailable);
    }

    /// <summary>The link traffic of the last few seconds, reported while linked.</summary>
    protected virtual void OnLinkStatistics(LinkPortStatistics statistics)
    {
    }

    private void ReportLinkStatistics()
    {
        if (_linkPort is not { } port || Stopwatch.GetElapsedTime(_linkReported) < TimeSpan.FromSeconds(5))
        {
            return;
        }
        _linkReported = Stopwatch.GetTimestamp();
        OnLinkStatistics(port.TakeStatistics());
    }

    // The machine's time restarted (cold boot, profile change) on the same machine: a port
    // keeps tones scheduled against the old clock, so the next frame starts a new one.
    private void RestartLinkPort()
    {
        _linkPort?.Dispose();
        _linkPort = null;
        _linkMachine = null;
        _linkPortTransport = null;
    }

    /// <summary>Keeps a link port on the running machine while the transport is connected and the device can link.</summary>
    private void SyncLinkPort()
    {
        ILinkTransport? transport = ConnectedLink;
        Gpl951xx? machine = _session?.Machine as Gpl951xx;
        LinkProfile? profile = _session?.Controls.Link;
        bool current = _linkPort is not null && transport is not null && profile is not null
            && _linkMachine == machine && _linkPortTransport == transport;
        if (_linkPort is not null && !current)
        {
            RestartLinkPort();
        }
        if (_linkPort is null && transport is not null && machine is not null && profile is not null)
        {
            _linkPort = new LinkPort(machine, profile, transport);
            _linkMachine = machine;
            _linkPortTransport = transport;
        }
    }
}
