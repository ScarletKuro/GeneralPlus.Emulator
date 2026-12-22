// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Hosting;

namespace GeneralPlus.Player;

/// <summary>Runs the emulator for the desktop window.</summary>
internal sealed partial class PlayerHost(IVideoOutput video, string dataDirectory, Func<IAudioOutput?> openAudio)
    : LocalEmulatorHost(video, dataDirectory)
{
    /// <summary>Asks where an exported save goes and writes it there; called on the interface thread.</summary>
    public Func<string, byte[], Task>? Exporter { get; set; }

    /// <inheritdoc/>
    protected override DeviceProfileCatalog LoadProfiles() => EmbeddedProfiles.Load(typeof(PlayerHost).Assembly);

    /// <inheritdoc/>
    protected override IAudioOutput? CreateAudio() => openAudio();

    /// <inheritdoc/>
    protected override Task ExportAsync(string fileName, byte[] container)
    {
        return Exporter?.Invoke(fileName, container) ?? Task.CompletedTask;
    }
}
