// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;
using GeneralPlus.Hosting;

namespace GeneralPlus.Mobile;

internal sealed partial class AndroidEmulatorHost
{
    // Set from the interface; read by the emulation thread.
    private volatile BleLinkTransport? _linkTransport;
    private LinkStatus _linkStatus = LinkStatus.Off;


    public override bool CanLink => true;

    public override async Task<LinkStatus> LinkAsync(LinkMode mode)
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
    }

    private void ReportLink(LinkStatus status)
    {
        _linkStatus = status;
        Events?.OnLinkStatus(status);
    }

    protected override ILinkTransport? ConnectedLink => _linkTransport is { Connected: true } transport ? transport : null;

    /// <summary>Logs the link traffic, so a failing exchange can be diagnosed.</summary>
    protected override void OnLinkStatistics(LinkPortStatistics statistics)
    {
        BleLinkTransport.Log($"signals: {statistics.SentChanges} sent, {statistics.ReceivedChanges} received, "
            + $"{statistics.LateChanges} late (latest {statistics.LongestLateMilliseconds:F0} ms), {statistics.HeldFrames} frames held, waited {statistics.WaitedMilliseconds:F0} ms; "
            + _linkTransport?.TakeStatistics());
    }
}
