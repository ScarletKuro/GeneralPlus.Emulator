// SPDX-License-Identifier: GPL-2.0-or-later
using System.Reflection;
using System.Text;
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Core.Chips.Gpl951xx;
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
    private readonly byte[] _game;
    private readonly byte[]? _save;
    private readonly HandheldControls _controls;
    private readonly string _directory;

    /// <param name="game">The game image.</param>
    /// <param name="save">A save to resume, or null to boot.</param>
    public GameMachines(byte[] game, byte[]? save)
    {
        _game = game;
        _save = save;
        _controls = LoadProfiles().Resolve(game, "auto");
        // Saves load from files, which here live in the runtime's in-memory file system.
        _directory = Path.Combine(Path.GetTempPath(), $"generalplus-check-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);
    }

    /// <summary>A fresh machine, running guest code with <paramref name="compiler"/> or interpreting it when null.</summary>
    /// <exception cref="InvalidDataException">The save has no resumable session.</exception>
    public Gpl951xx Create(BlockCompiler? compiler)
    {
        Gpl951xx machine = CreateMachine();
        machine.Cpu.BlockCompiler = compiler;
        return machine;
    }

    private Gpl951xx CreateMachine()
    {
        if (_save is null)
        {
            var machine = new Gpl951xx([], SpiImageEncoding.Normalize(_game), bootMode: BootMode.Independent);
            _controls.ConfigureHardware(machine);
            return machine;
        }
        string rom = Path.Combine(_directory, "game.bin");
        string save = Path.Combine(_directory, "game.sav");
        File.WriteAllBytes(rom, _game);
        File.WriteAllBytes(save, _save);
        PersistentSession session = PersistentSession.LoadIndependent(rom, save);
        _controls.ConfigureHardware(session.Machine);
        if (!session.RestoreSession())
        {
            throw new InvalidDataException("The save has no resumable session.");
        }
        _controls.ConfigureHardware(session.Machine);
        return session.Machine;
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
