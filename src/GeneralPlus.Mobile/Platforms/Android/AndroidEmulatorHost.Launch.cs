// SPDX-License-Identifier: GPL-2.0-or-later
using Android.Content;
using GeneralPlus.Hosting;

namespace GeneralPlus.Mobile;

internal sealed partial class AndroidEmulatorHost
{
    private HostLaunch? _launch;

    /// <summary>
    /// Takes a game to open at startup from the activity's intent, as automated tests start
    /// the app: extras <c>rom</c> and optionally <c>save</c> name files in the app's own
    /// external files folder, and <c>link</c> is <c>host</c> or <c>join</c>.
    /// </summary>
    public void RequestLaunch(Intent? intent, string directory)
    {
        if (intent?.GetStringExtra("rom") is not { Length: > 0 } rom)
        {
            return;
        }
        try
        {
            byte[]? save = intent.GetStringExtra("save") is { Length: > 0 } saveName
                ? File.ReadAllBytes(Path.Combine(directory, saveName))
                : null;
            LinkMode? link = intent.GetStringExtra("link") switch
            {
                "host" => LinkMode.Host,
                "join" => LinkMode.Join,
                _ => null,
            };
            _launch = new HostLaunch(rom, File.ReadAllBytes(Path.Combine(directory, rom)), save, link);
        }
        catch (IOException exception)
        {
            BleLinkTransport.Log($"launch: {exception.Message}");
        }
    }

    // The launch is acted on once, by the first interface that starts.
    protected override HostLaunch? TakeLaunch()
    {
        HostLaunch? launch = _launch;
        _launch = null;
        return launch;
    }
}
