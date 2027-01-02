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
    /// <summary>Asks where an exported file goes and writes it there; called on the interface thread.</summary>
    public Func<string, string, byte[], Task>? Exporter { get; set; }

    /// <summary>What is wrong with the profiles beside the app, once started, or null.</summary>
    public string? ProfileProblem { get; private set; }

    /// <inheritdoc/>
    protected override DeviceProfileCatalog LoadProfiles()
    {
        if (arguments.ProfileDirectory is { } directory)
        {
            return DeviceProfileCatalog.LoadDirectory(directory);
        }
        PlayerProfiles profiles = PlayerProfiles.Load(PlayerProfiles.DefaultDirectory);
        ProfileProblem = profiles.Problem;
        return profiles.Catalog;
    }

    /// <inheritdoc/>
    protected override BlockCompiler? CreateCompiler()
    {
        // Never true in a Native AOT build, which leaves the compiler out altogether.
        return RuntimeFeature.IsDynamicCodeCompiled ? ILBlockCompiler.Create(background: true) : null;
    }

    /// <inheritdoc/>
    protected override IAudioOutput? CreateAudio() => openAudio();

    /// <inheritdoc/>
    protected override Task ExportAsync(string title, string fileName, byte[] contents)
    {
        return Exporter?.Invoke(title, fileName, contents) ?? Task.CompletedTask;
    }
}
