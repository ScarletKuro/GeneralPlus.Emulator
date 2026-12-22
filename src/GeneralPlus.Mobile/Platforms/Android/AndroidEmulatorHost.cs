// SPDX-License-Identifier: GPL-2.0-or-later
using System.Reflection;
using GeneralPlus.Compilation.IL;
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Hosting;
using Path = System.IO.Path;

namespace GeneralPlus.Mobile;

/// <summary>
/// The Android host: game code compiled to IL for the JIT, frames drawn on the
/// native surface behind the interface (<see cref="GameSurface"/>) and sound
/// through AudioTrack. Video and audio never pass through the WebView.
/// </summary>
internal sealed partial class AndroidEmulatorHost : LocalEmulatorHost
{
    private readonly GameSurface _surface;

    public AndroidEmulatorHost(GameSurface surface) : base(surface, FileSystem.AppDataDirectory)
    {
        _surface = surface;
    }

    /// <summary>The app's window is the screen.</summary>
    public override bool FillsScreen => true;

    /// <summary>Android's picker would gray out files whose extensions have no MIME type.</summary>
    public override bool FiltersFilesByExtension => false;

    /// <summary>Includes deep sleep, unlike the runtime's monotonic clocks.</summary>
    protected override long ElapsedMilliseconds => Android.OS.SystemClock.ElapsedRealtime();

    public override void SetPaused(bool paused)
    {
        SetMotionPaused(paused);
        base.SetPaused(paused);
    }

    public override void SetScreenBounds(ScreenBounds bounds)
    {
        _surface.SetBounds(bounds);
    }

    protected override BlockCompiler? CreateCompiler() => ILBlockCompiler.Create();

    protected override IAudioOutput CreateAudio() => new AudioTrackOutput();

    protected override async Task ExportAsync(string fileName, byte[] container)
    {
        string path = Path.Combine(FileSystem.CacheDirectory, fileName);
        await File.WriteAllBytesAsync(path, container);
        await Share.Default.RequestAsync(new ShareFileRequest("Export save", new ShareFile(path)));
    }

    protected override DeviceProfileCatalog LoadProfiles() => DeviceProfileCatalog.Load(EmbeddedProfiles());

    private static IEnumerable<(string Name, string Json)> EmbeddedProfiles()
    {
        Assembly assembly = typeof(AndroidEmulatorHost).Assembly;
        foreach (string resource in assembly.GetManifestResourceNames())
        {
            if (!resource.StartsWith("profile:", StringComparison.Ordinal))
            {
                continue;
            }
            using System.IO.Stream stream = assembly.GetManifestResourceStream(resource)
                ?? throw new InvalidDataException($"Embedded profile '{resource}' is missing.");
            using var reader = new StreamReader(stream);
            yield return (resource["profile:".Length..], reader.ReadToEnd());
        }
    }
}
