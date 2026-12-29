// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using System.Runtime.InteropServices;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using GeneralPlus.Diagnostics.Scenarios;

namespace GeneralPlus.RuntimeBench;

/// <summary>
/// The timed last frames of a workload on one machine, which can be rewound to
/// their start: the frames before them are played once instead of in every run.
/// </summary>
internal sealed class BenchmarkSection
{
    private readonly IMachine _machine;
    private readonly Func<ScenarioPlayback?> _createPlayback;
    private readonly int _frames;
    private readonly int _firstTimed;
    private readonly byte[]? _start;
    // The pin levels at the start: a checkpoint leaves held buttons to the host.
    private readonly ushort[] _heldLevels;
    private ScenarioPlayback? _playback;

    /// <summary>Plays the frames before the timed ones.</summary>
    /// <param name="machine">A machine that has not run.</param>
    /// <param name="createPlayback">Releases the machine's inputs and creates the scenario's playback on them, or null without a scenario.</param>
    /// <param name="frames">Frames of the whole workload.</param>
    /// <param name="timedFrames">How many of them, at the end, are timed.</param>
    public BenchmarkSection(IMachine machine, Func<ScenarioPlayback?> createPlayback, int frames, int timedFrames)
    {
        _machine = machine;
        _createPlayback = createPlayback;
        _frames = frames;
        _firstTimed = frames - timedFrames;
        _playback = createPlayback();
        bool movedInputs = false;
        for (int frame = 0; frame < _firstTimed; frame++)
        {
            _playback?.BeforeFrame(frame);
            // Models that move over time, such as an encoder, are in no checkpoint,
            // and applying their events again would repeat finished movements.
            movedInputs |= machine is ITimedInputMachine { SampleInputs: not null };
            machine.RunFrame();
        }
        // Without earlier frames the timed ones include startup, which needs a fresh machine.
        _start = _firstTimed == 0 || movedInputs ? null : machine.CreateCheckpoint();
        _heldLevels = [.. machine.Buttons];
    }

    /// <summary>Runs and times the frames once; <see cref="TryRewind"/> must succeed before another run.</summary>
    public BenchmarkResult Run()
    {
        long started = Stopwatch.GetTimestamp();
        for (int frame = _firstTimed; frame < _frames; frame++)
        {
            _playback?.BeforeFrame(frame);
            _machine.RunFrame();
        }
        double milliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        return new BenchmarkResult(State(), milliseconds, _machine.Cpu.CompiledBlocks, _machine.Cpu.UncompilableBlocks, _machine.Cpu.InterpretedAgainBlocks);
    }

    /// <summary>
    /// Returns the machine to the first timed frame, keeping its decoded and
    /// compiled code. False if it cannot: the frames wrote to the cartridge, nothing
    /// comes before them, or an input before them moves over time.
    /// </summary>
    public bool TryRewind()
    {
        if (_start is null)
        {
            return false;
        }
        // Forgets which loops did not repeat: that is kept by instruction
        // count, which the checkpoint sets back.
        _machine.Reset();
        // Bring the host's input models to the first timed frame. The machine takes
        // these events as new edges and key presses, which the checkpoint undoes.
        _playback = _createPlayback();
        for (int frame = 0; frame < _firstTimed; frame++)
        {
            _playback?.BeforeFrame(frame);
        }
        if (!_machine.TryRestoreCheckpoint(_start, out _))
        {
            return false;
        }
        _heldLevels.CopyTo(_machine.Buttons, 0);
        return true;
    }

    /// <summary>Releases the generated code the machine installed.</summary>
    public void Close()
    {
        _machine.Cpu.BlockCompiler = null;
    }

    private string State()
    {
        ulong hash = 14695981039346656037UL;
        // Other chips run from external RAM too, which only their whole state covers.
        ReadOnlySpan<ushort> memory = _machine is Gpl951xx gpl951
            ? gpl951.Bus.Memory
            : MemoryMarshal.Cast<byte, ushort>(_machine.CreateDiagnosticState());
        foreach (ushort word in memory)
        {
            hash = (hash ^ word) * 1099511628211UL;
        }
        foreach (uint pixel in _machine.Pixels)
        {
            hash = (hash ^ pixel) * 1099511628211UL;
        }
        return $"{hash:x16}/{_machine.Instructions}";
    }
}
