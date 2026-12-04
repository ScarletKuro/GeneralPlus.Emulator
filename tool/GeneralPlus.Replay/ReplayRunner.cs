// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using GeneralPlus.Core.Hardware;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;

namespace GeneralPlus.Replay;

/// <summary>
/// Opens a game as the frontends do, optionally from a save, and plays an
/// input script: one screenshot per step, and the cost and watched RAM of
/// every frame.
/// </summary>
/// <remarks>
/// Emulation is deterministic, so repeated runs execute the same frames; their
/// fastest times show what a frame costs without host interruptions.
/// </remarks>
internal sealed class ReplayRunner
{
    private static readonly string[] DirectionNames = ["left", "right", "up", "down"];
    private const int FirstDirection = 4;
    private const int InputSlots = 8;
    private readonly ReplayOptions _options;
    private readonly IReadOnlyList<InputStep> _steps;
    private readonly DeviceProfileCatalog _catalog;

    public ReplayRunner(ReplayOptions options, IReadOnlyList<InputStep> steps)
    {
        _options = options;
        _steps = steps;
        _catalog = DeviceProfileCatalog.LoadDirectory(Path.Combine(AppContext.BaseDirectory, "profiles"));
    }

    /// <summary>The resolved board, set by <see cref="Run"/>.</summary>
    public HandheldControls? Controls { get; private set; }

    /// <summary>Whether the save's running checkpoint was restored, rather than booting.</summary>
    public bool Resumed { get; private set; }

    /// <summary>Whether every run executed the same instruction counts.</summary>
    public bool Deterministic { get; private set; } = true;

    public IReadOnlyList<FrameRecord> Run()
    {
        Directory.CreateDirectory(_options.Output);
        FrameRecord[]? best = null;
        for (int run = 0; run < _options.Repeat; run++)
        {
            bool last = run == _options.Repeat - 1;
            FrameRecord[] frames = RunOnce(writeScreenshots: last);
            best = best is null ? frames : Fastest(best, frames);
        }
        return best!;
    }

    private FrameRecord[] RunOnce(bool writeScreenshots)
    {
        // Loading reads the save; nothing here writes it back.
        PersistentSession session = _options.Boot is null
            ? PersistentSession.LoadIndependent(_options.Rom, _options.Save)
            : PersistentSession.Load(_options.Boot, _options.Rom, _options.Save);
        HandheldControls controls = _catalog.Resolve(File.ReadAllBytes(_options.Rom), _options.Profile);
        Gpl951xx machine = session.Machine;
        Resumed = session.RestoreSession() && controls.Definition.MatchesCheckpointHardware(machine);
        if (_options.Save is not null && !Resumed)
        {
            // As the frontends: a checkpoint from a different board keeps its
            // flash and clock but boots again.
            machine.Reset();
        }
        controls.ConfigureHardware(machine);
        Controls = controls;

        var frames = new List<FrameRecord>();
        uint held = 0;
        for (int stepIndex = 0; stepIndex < _steps.Count; stepIndex++)
        {
            InputStep step = _steps[stepIndex];
            uint wanted = InputMask(step, controls);
            for (int slot = 0; slot < InputSlots; slot++)
            {
                uint bit = 1u << slot;
                if (((wanted ^ held) & bit) != 0)
                {
                    controls.SetButton(machine, slot, (wanted & bit) != 0);
                }
            }
            held = wanted;
            for (int frame = 0; frame < step.Frames; frame++)
            {
                ulong instructions = machine.Instructions;
                long started = Stopwatch.GetTimestamp();
                machine.RunFrame();
                double milliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                frames.Add(new FrameRecord(frames.Count, stepIndex, milliseconds, machine.Instructions - instructions,
                    _options.Watches.Select(address => machine.Bus.Read(address)).ToArray()));
            }
            if (writeScreenshots)
            {
                string name = $"step-{stepIndex + 1:D3}-frame-{frames.Count:D5}.png";
                PngWriter.Write(Path.Combine(_options.Output, name), machine.Pixels, machine.PixelWidth, machine.PixelHeight);
            }
        }
        return frames.ToArray();
    }

    /// <summary>Input slots held during a step: buttons by profile id, then directions.</summary>
    private static uint InputMask(InputStep step, HandheldControls controls)
    {
        uint mask = 0;
        foreach (string name in step.Inputs)
        {
            int direction = Array.IndexOf(DirectionNames, name.ToLowerInvariant());
            int slot = direction >= 0 ? FirstDirection + direction : controls.ButtonIndex(name);
            if (slot < 0)
            {
                string buttons = string.Join(", ", Enumerable.Range(0, controls.ButtonCount).Select(controls.ButtonId));
                throw new FormatException(
                    $"Script line {step.Line}: unknown input '{name}'. {controls.Name} has buttons {buttons} and directions left, right, up, down.");
            }
            mask |= 1u << slot;
        }
        return mask;
    }

    private FrameRecord[] Fastest(FrameRecord[] best, FrameRecord[] run)
    {
        var result = new FrameRecord[best.Length];
        for (int index = 0; index < best.Length; index++)
        {
            if (best[index].Instructions != run[index].Instructions)
            {
                Deterministic = false;
            }
            // Keep the latest run's values; only the time is the minimum.
            result[index] = run[index] with { Milliseconds = Math.Min(best[index].Milliseconds, run[index].Milliseconds) };
        }
        return result;
    }
}
