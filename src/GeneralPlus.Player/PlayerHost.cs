// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.CompilerServices;
using GeneralPlus.Compilation.IL;
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Hosting;

namespace GeneralPlus.Player;

/// <summary>Runs the emulator for the desktop window.</summary>
internal sealed partial class PlayerHost(IVideoOutput video, PlayerArguments arguments, Func<IAudioOutput?> openAudio)
    : LocalEmulatorHost(video, arguments.DataDirectory)
{
    /// <summary>Asks where an exported save goes and writes it there; called on the interface thread.</summary>
    public Func<string, byte[], Task>? Exporter { get; set; }

    /// <inheritdoc/>
    protected override DeviceProfileCatalog LoadProfiles()
    {
        return arguments.ProfileDirectory is { } directory
            ? DeviceProfileCatalog.LoadDirectory(directory) : EmbeddedProfiles.Load(typeof(PlayerHost).Assembly);
    }

    /// <inheritdoc/>
    protected override BlockCompiler? CreateCompiler()
    {
        // Never true in a Native AOT build, which leaves the compiler out altogether.
        return RuntimeFeature.IsDynamicCodeCompiled ? ILBlockCompiler.Create() : null;
    }

    /// <inheritdoc/>
    protected override IAudioOutput? CreateAudio() => openAudio();

    /// <inheritdoc/>
    protected override Task ExportAsync(string fileName, byte[] container)
    {
        return Exporter?.Invoke(fileName, container) ?? Task.CompletedTask;
    }
}
