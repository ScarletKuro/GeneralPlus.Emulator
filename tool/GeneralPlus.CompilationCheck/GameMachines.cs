// SPDX-License-Identifier: GPL-2.0-or-later
using System.Reflection;
using System.Text;
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.CompilationCheck;

/// <summary>
/// Fresh machines for one game as the desktop builds them: independent boot,
/// board profile applied, and the save's session resumed when there is one.
/// </summary>
internal sealed class GameMachines
{
    private readonly RomImage _game;
    private readonly byte[]? _save;
    private readonly HandheldControls _controls;

    /// <param name="game">The game image.</param>
    /// <param name="save">A save to resume, or null to boot.</param>
    public GameMachines(byte[] game, byte[]? save)
    {
        _game = new RomImage(game);
        _save = save;
        _controls = LoadProfiles().ResolveOrDefault(_game, "auto");
    }

    /// <summary>A fresh machine, running guest code with <paramref name="compiler"/> or interpreting it when null.</summary>
    /// <exception cref="InvalidDataException">The save has no resumable session.</exception>
    public IMachine Create(BlockCompiler? compiler)
    {
        var policy = _save is null ? CheckpointPolicy.ColdBoot : CheckpointPolicy.RequireResume;
        IMachine machine = DeviceSession.Open(_game, _controls, _save, policy).Machine;
        machine.Cpu.BlockCompiler = compiler;
        return machine;
    }

    private static DeviceProfileCatalog LoadProfiles()
    {
        Assembly assembly = typeof(GameMachines).Assembly;
        var profiles = new List<(string, string)>();
        foreach (string name in assembly.GetManifestResourceNames())
        {
            if (!name.StartsWith("profile:", StringComparison.Ordinal))
            {
                continue;
            }
            using Stream stream = assembly.GetManifestResourceStream(name)
                ?? throw new InvalidDataException($"Embedded profile '{name}' is missing.");
            using var reader = new StreamReader(stream, Encoding.UTF8);
            profiles.Add((name["profile:".Length..], reader.ReadToEnd()));
        }
        return DeviceProfileCatalog.Load(profiles);
    }
}
