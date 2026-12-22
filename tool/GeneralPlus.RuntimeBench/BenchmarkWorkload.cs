// SPDX-License-Identifier: GPL-2.0-or-later
using System.Reflection;
using System.Text;
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Diagnostics.Scenarios;

namespace GeneralPlus.RuntimeBench;

/// <summary>
/// A game image, optional save and optional input scenario, with the board
/// profiles embedded at build time. Machines are built as the desktop does:
/// independent boot, profile applied, save resumed; the scenario's inputs
/// then play as Replay plays them.
/// </summary>
internal sealed class BenchmarkWorkload
{
    public const int FramesPerSecond = 30;

    private readonly byte[] _game;
    private readonly byte[]? _save;
    private readonly ReplayScenario? _scenario;
    private readonly HandheldControls _controls;

    private BenchmarkWorkload(byte[] game, byte[]? save, byte[]? script, HandheldControls controls)
    {
        _game = game;
        _save = save;
        _controls = controls;
        if (script is not null)
        {
            // Scenarios load from files; WebAssembly has an in-memory file system.
            string directory = Path.Combine(Path.GetTempPath(), $"generalplus-runtimebench-{Guid.NewGuid():N}");
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "scenario.json");
            File.WriteAllBytes(path, script);
            _scenario = ScenarioFile.Read(path, controls);
        }
    }

    /// <param name="game">The game image.</param>
    /// <param name="save">A save whose session each run resumes, or null to boot.</param>
    /// <param name="script">An input scenario each run plays, or null for none.</param>
    /// <exception cref="FormatException">The scenario is malformed.</exception>
    public static BenchmarkWorkload Load(byte[] game, byte[]? save, byte[]? script)
    {
        Assembly assembly = typeof(BenchmarkWorkload).Assembly;
        var profiles = assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith("profile:", StringComparison.Ordinal))
            .Select(name => (name["profile:".Length..], Encoding.UTF8.GetString(Resource(assembly, name))))
            .ToList();
        HandheldControls controls = DeviceProfileCatalog.Load(profiles).Resolve(game, "auto");
        return new BenchmarkWorkload(game, save, script, controls);
    }

    /// <summary>Generated code for new machines, or null to interpret.</summary>
    public BlockCompiler? BlockCompiler { get; set; }

    /// <summary>Frames a run emulates: the scenario's, or <paramref name="timedFrames"/> without one.</summary>
    public int Frames(int timedFrames)
    {
        return _scenario?.Frames ?? timedFrames;
    }

    /// <summary>Opens a fresh machine and plays the frames before the last <paramref name="timedFrames"/>.</summary>
    /// <remarks>A scenario reaches gameplay in those frames, which are not measured.</remarks>
    public BenchmarkSection OpenSection(int frames, int timedFrames)
    {
        IMachine machine = OpenSession().Machine;
        return new BenchmarkSection(machine, () => CreatePlayback(machine), frames, timedFrames);
    }

    private ScenarioPlayback? CreatePlayback(IMachine machine)
    {
        if (_scenario is null)
        {
            return null;
        }
        var inputs = new DeviceInputs(machine, _controls);
        inputs.Release();
        return new ScenarioPlayback(_scenario, inputs);
    }

    private DeviceSession OpenSession()
    {
        // A NAND save holds storage only; an SPI save must resume.
        CheckpointPolicy policy = _save is not null && _controls.Cartridge == CartridgeFormat.Spi
            ? CheckpointPolicy.RequireResume
            : CheckpointPolicy.ColdBoot;
        DeviceSession session = DeviceSession.Open(_game, _controls, _save, policy);
        session.SetCompiler(BlockCompiler);
        return session;
    }

    private static byte[] Resource(Assembly assembly, string name)
    {
        using Stream stream = assembly.GetManifestResourceStream(name)
            ?? throw new InvalidDataException($"Embedded profile '{name}' is missing.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}
