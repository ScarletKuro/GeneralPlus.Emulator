// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Interface;

namespace GeneralPlus.Mobile;

internal sealed partial class AndroidEmulatorHost
{
    // Set from the interface; read by the emulation thread.
    private volatile BleLinkTransport? _linkTransport;
    private LinkStatus _linkStatus = LinkStatus.Off;

    // Emulation thread only: the port joining the running machine to the transport.
    private LinkPort? _linkPort;
    private Gpl951xx? _linkMachine;
    private BleLinkTransport? _linkPortTransport;
    private long _linkReported;

    public bool CanLink => true;

    public async Task<LinkStatus> LinkAsync(LinkMode mode)
    {
        CloseLink();
        if (mode == LinkMode.Disconnect)
        {
            ReportLink(LinkStatus.Off);
            return LinkStatus.Off;
        }
        await RequestBluetoothAsync();
        _linkTransport = BleLinkTransport.Start(Platform.AppContext, mode == LinkMode.Host, ReportLink);
        return _linkStatus;
    }

    private static async Task RequestBluetoothAsync()
    {
        // Android 12 grants scanning, connecting and advertising together; before
        // it, finding nearby devices needs location permission.
        PermissionStatus status = await MainThread.InvokeOnMainThreadAsync(() => OperatingSystem.IsAndroidVersionAtLeast(31)
            ? Permissions.RequestAsync<Permissions.Bluetooth>()
            : Permissions.RequestAsync<Permissions.LocationWhenInUse>());
        if (status != PermissionStatus.Granted)
        {
            throw new EmulatorHostException("Linking needs permission to use Bluetooth with nearby devices.");
        }
    }

    private void CloseLink()
    {
        BleLinkTransport? transport = _linkTransport;
        _linkTransport = null;
        transport?.Dispose();
        _wake.Set();
    }

    private void ReportLink(LinkStatus status)
    {
        _linkStatus = status;
        _events?.OnLinkStatus(status);
    }

    /// <summary>Logs the link traffic every few seconds while linked, so a failing exchange can be diagnosed.</summary>
    private void ReportLinkStatistics()
    {
        if (_linkPort is not { } port || _linkPortTransport is not { } transport
            || Stopwatch.GetElapsedTime(_linkReported) < TimeSpan.FromSeconds(5))
        {
            return;
        }
        _linkReported = Stopwatch.GetTimestamp();
        LinkPortStatistics tones = port.TakeStatistics();
        BleLinkTransport.Log($"tones: {tones.SentChanges} sent, {tones.ReceivedChanges} received, "
            + $"{tones.LateChanges} late (latest {tones.LongestLateMilliseconds:F0} ms), {tones.HeldFrames} frames held; "
            + transport.TakeStatistics());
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
        BleLinkTransport? transport = _linkTransport is { Connected: true } connected ? connected : null;
        Gpl951xx? machine = _session?.Machine as Gpl951xx;
        LinkProfile? profile = _session?.Controls.Link;
        bool current = _linkPort is not null && transport is not null && profile is not null
            && _linkMachine == machine && _linkPortTransport == transport;
        if (_linkPort is not null && !current)
        {
            _linkPort.Dispose();
            _linkPort = null;
            _linkMachine = null;
            _linkPortTransport = null;
        }
        if (_linkPort is null && transport is not null && machine is not null && profile is not null)
        {
            _linkPort = new LinkPort(machine, profile, transport);
            _linkMachine = machine;
            _linkPortTransport = transport;
        }
    }
}
