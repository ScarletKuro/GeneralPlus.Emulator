// SPDX-License-Identifier: GPL-2.0-or-later
using System.Reflection;
using System.Text;
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Core.Hardware;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.RuntimeBench;

/// <summary>
/// The game image, optional save and board profiles embedded at build time,
/// so the WebAssembly build needs no host file access. Each run builds a fresh
/// machine as the desktop does: independent boot, profile applied, save resumed.
/// </summary>
internal sealed class BenchmarkWorkload
{
    public const int FramesPerSecond = 30;

    private readonly byte[] _game;
    private readonly byte[]? _save;
    private readonly HandheldControls _controls;
    private readonly string _directory;

    private BenchmarkWorkload(byte[] game, byte[]? save, HandheldControls controls)
    {
        _game = game;
        _save = save;
        _controls = controls;
        // WebAssembly has an in-memory file system; saves load from files.
        _directory = Path.Combine(Path.GetTempPath(), "generalplus-runtimebench-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
    }

    /// <exception cref="InvalidOperationException">No game was embedded.</exception>
    public static BenchmarkWorkload Load()
    {
        Assembly assembly = typeof(BenchmarkWorkload).Assembly;
        byte[] game = Resource(assembly, "game.bin")
            ?? throw new InvalidOperationException("No game embedded: build with -p:BenchmarkRom=PATH (and optionally -p:BenchmarkSave=PATH).");
        byte[]? save = Resource(assembly, "game.sav");
        var profiles = assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith("profile:", StringComparison.Ordinal))
            .Select(name => (name["profile:".Length..], Encoding.UTF8.GetString(Resource(assembly, name)!)))
            .ToList();
        HandheldControls controls = DeviceProfileCatalog.Load(profiles).Resolve(game, "auto");
        return new BenchmarkWorkload(game, save, controls);
    }

    /// <summary>Generated code for new machines, or null to interpret.</summary>
    public CompiledCodeHost? CompiledCode { get; set; }

    /// <summary>Emulates <paramref name="frames"/> frames on a fresh machine.</summary>
    public BenchmarkResult Run(int frames)
    {
        Gpl951xx machine = CreateMachine(CompiledCode);
        for (int frame = 0; frame < frames; frame++)
        {
            machine.RunFrame();
        }
        // Releases the generated code the machine installed.
        machine.Cpu.CompiledCode = null;
        ulong hash = 14695981039346656037UL;
        foreach (ushort word in machine.Bus.Memory)
        {
            hash = (hash ^ word) * 1099511628211UL;
        }
        foreach (uint pixel in machine.Pixels)
        {
            hash = (hash ^ pixel) * 1099511628211UL;
        }
        return new BenchmarkResult($"{hash:x16}/{machine.Instructions}", machine.Cpu.CompiledBlocks, machine.Cpu.UncompilableBlocks, machine.Cpu.InterpretedAgainBlocks);
    }

    /// <summary>A fresh machine as the benchmark uses, with or without generated code.</summary>
    public Gpl951xx CreateMachine(CompiledCodeHost? compiledCode)
    {
        Gpl951xx machine = CreateMachine();
        machine.Cpu.CompiledCode = compiledCode;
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
            throw new InvalidDataException("The embedded save has no resumable session.");
        }
        _controls.ConfigureHardware(session.Machine);
        return session.Machine;
    }

    private static byte[]? Resource(Assembly assembly, string name)
    {
        using Stream? stream = assembly.GetManifestResourceStream(name);
        if (stream is null)
        {
            return null;
        }
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}
