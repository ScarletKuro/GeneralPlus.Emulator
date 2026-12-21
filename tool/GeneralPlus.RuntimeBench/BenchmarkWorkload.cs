// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using System.Reflection;
using System.Text;
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Diagnostics.Scenarios;

namespace GeneralPlus.RuntimeBench;

/// <summary>
/// A game image, optional save and optional input scenario, with the board
/// profiles embedded at build time. Each run builds a fresh machine as the
/// desktop does: independent boot, profile applied, save resumed; the
/// scenario's inputs then play as Replay plays them.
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

    /// <summary>
    /// Emulates <paramref name="frames"/> frames on a fresh machine, playing
    /// the scenario's inputs, and times the last <paramref name="timedFrames"/>:
    /// a scenario reaches gameplay first, which is not measured.
    /// </summary>
    public BenchmarkResult Run(int frames, int timedFrames)
    {
        IMachine machine = OpenSession().Machine;
        ScenarioPlayback? playback = _scenario is null ? null : new ScenarioPlayback(_scenario, new DeviceInputs(machine, _controls));
        int timedFrom = frames - timedFrames;
        long started = Stopwatch.GetTimestamp();
        for (int frame = 0; frame < frames; frame++)
        {
            if (frame == timedFrom)
            {
                started = Stopwatch.GetTimestamp();
            }
            playback?.BeforeFrame(frame);
            machine.RunFrame();
        }
        double milliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        // Releases the generated code the machine installed.
        machine.Cpu.BlockCompiler = null;
        ulong hash = 14695981039346656037UL;
        if (machine is Gpl951xx gpl951)
        {
            foreach (ushort word in gpl951.Bus.Memory)
            {
                hash = (hash ^ word) * 1099511628211UL;
            }
        }
        foreach (uint pixel in machine.Pixels)
        {
            hash = (hash ^ pixel) * 1099511628211UL;
        }
        return new BenchmarkResult($"{hash:x16}/{machine.Instructions}", milliseconds, machine.Cpu.CompiledBlocks, machine.Cpu.UncompilableBlocks, machine.Cpu.InterpretedAgainBlocks);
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
