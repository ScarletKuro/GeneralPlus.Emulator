// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Diagnostics;
using GeneralPlus.Diagnostics.Scenarios;
using GeneralPlus.Diagnostics.Traces;
using GeneralPlus.Diagnostics.Traces.Divergence;

namespace GeneralPlus.Replay;

/// <summary>
/// Plays a scenario, or the attract input, frame by frame: checks assertions
/// and baselines, records each frame's cost, and fingerprints RAM, the frame
/// buffer, the audio stream and machine time after every emulated second.
/// Identical fingerprints show two builds emulate identically.
/// </summary>
internal sealed class ReplayRunner(ReplayOptions options)
{
    private const int FramesPerSecond = 30;

    private static readonly string[] OutputNames =
        ["run.json", "metadata.json", "report.json", "frames.csv", "frames.jsonl", "frames.jsonl.gz", "trace.txt"];

    public ReplayResult Run()
    {
        DiagnosticSession first = OpenSession();
        string? output = options.Output;
        if (output is not null)
        {
            OutputProtection.EnsureDistinct(OutputNames.Select(name => Path.Combine(output, name)), options.Inputs);
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "report.json"), DiagnosticJson.Serialize(
                new ReplayReportDocument(1, Passed: false, Status: "running"), ReplayJsonContext.Default.ReplayReportDocument));
            RunEnvironment.Write(output);
        }
        if (options.Trace is not null)
        {
            OutputProtection.EnsureDistinct([options.Trace], options.Inputs);
        }
        string? archive = output is null ? null : Path.Combine(output, "frames.jsonl.gz");
        if (options.Expect is not null && archive is not null
            && Path.GetFullPath(options.Expect).Equals(Path.GetFullPath(archive), StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Output must be separate from the baseline directory.");
        }
        ReplayResult best = RunOnce(first, 0, archive);
        for (int run = 1; run < options.Repeat; run++)
        {
            ReplayResult result = RunOnce(OpenSession(), run, archive);
            best = best with { Frames = Fastest(best.Frames, result.Frames) };
        }
        return best with { Seconds = HostTimes(best.Seconds, best.Frames) };
    }

    private DiagnosticSession OpenSession()
    {
        var loaded = new DiagnosticSession(options.Rom, options.Boot, options.Save, options.Profile, options.Profiles);
        if (loaded.Device.Machine is not Gpl951xx && options.NeedsCheckpoints)
        {
            throw new NotSupportedException("--diagnostics, --expect, --repeat, --step-check and --export-save need a GPL951xx device.");
        }
        uint ramEnd = loaded.Device.Machine.Cpu.Layout.RamEnd;
        if (options.Watches.Any(address => address >= ramEnd))
        {
            throw new ArgumentException($"Watches must be plain RAM below word address 0x{ramEnd:x}.");
        }
        return loaded;
    }

    private ReplayResult RunOnce(DiagnosticSession loaded, int run, string? archive)
    {
        string? output = options.Output;
        IMachine machine = loaded.Device.Machine;
        // Whole-state fingerprints, loop fast-forward and checkpoints exist on this chip only.
        Gpl951xx? spi = machine as Gpl951xx;
        HandheldControls controls = loaded.Controls;
        ReplayScenario? scenario = options.Script is null ? null : ScenarioFile.Read(options.Script, controls);
        TraceMetadata metadata = TraceMetadata.Create(options.Rom, options.Boot, options.Save, controls, options.Script);
        if (scenario is not null)
        {
            metadata.Validate(scenario);
            if (scenario.InitialSave is not null && !loaded.Resumed)
            {
                throw new InvalidDataException("Recorded scenarios require their initial running checkpoint.");
            }
        }
        if (output is not null)
        {
            File.WriteAllText(Path.Combine(output, "metadata.json"), DiagnosticJson.Serialize(metadata, DiagnosticJsonContext.Default.TraceMetadata));
        }
        ScenarioPlayback? playback = scenario is null ? null : new(scenario, new DeviceInputs(machine, controls));
        string divergence = Path.Combine(output ?? "", "divergence");
        using FrameTraceWriter? writer = archive is not null && run == 0 && (options.Diagnostics || options.Repeat > 1) ? new(archive, metadata) : null;
        using FrameVerifier? repeated = run > 0 && archive is not null ? new(archive, metadata, divergence) : null;
        using FrameVerifier? expected = options.Expect is null ? null : new(options.Expect, metadata, divergence);
        bool full = writer is not null || repeated is not null || expected is not null;
        using HardwareHistory? history = full && spi is not null ? new(spi) : null;
        int count = scenario?.Frames ?? checked(options.Seconds * FramesPerSecond);
        var frames = new FrameRecord[count];
        var seconds = new List<TraceSecond>();
        using var audio = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        // Stepping is slow: check the first run only.
        StepChecker? stepChecker = options.StepCheck && run == 0 ? new StepChecker(options) : null;
        int step = 0;
        using WaveWriter? wave = options.Audio is string audioPath && run == options.Repeat - 1 ? new WaveWriter(audioPath) : null;
        for (int frame = 0; frame < count; frame++)
        {
            int completed = frame + 1;
            long started = Stopwatch.GetTimestamp();
            if (playback is null)
            {
                PressAttractButtons(machine, controls, frame);
            }
            else
            {
                playback.BeforeFrame(frame);
            }
            ulong before = machine.Instructions;
            ulong skippedBefore = spi?.SkippedLoopInstructions ?? 0;
            long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            machine.RunFrame();
            long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
            audio.AppendData(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(machine.Audio)));
            wave?.Append(CollectionsMarshal.AsSpan(machine.Audio));
            double milliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            if (spi is not null)
            {
                stepChecker?.Check(frame, spi);
            }

            ScenarioAssertion[] checks = scenario?.Assertions.Where(check => check.Frame == completed).ToArray() ?? [];
            FrameSnapshot? snapshot = full && spi is not null ? FrameSnapshot.Capture(spi, completed, history) : null;
            FrameFingerprint? fingerprint = snapshot?.Fingerprint
                ?? (spi is not null && (output is not null || checks.Length > 0) ? FrameFingerprint.Capture(spi, completed) : null);
            if (snapshot is not null)
            {
                writer?.Write(snapshot);
                repeated?.Check(snapshot);
                expected?.Check(snapshot);
            }
            foreach (ScenarioAssertion check in checks)
            {
                string? failure = AssertionEvaluator.Check(check, machine, fingerprint, loaded.Resumed);
                if (failure is not null)
                {
                    if (output is not null && spi is not null)
                    {
                        DivergenceReport.Write(divergence, null, snapshot ?? FrameSnapshot.Capture(spi, completed, history), failure);
                    }
                    throw new VerificationException(failure);
                }
            }
            frames[frame] = new FrameRecord(frame, step, Inputs(scenario, frame), milliseconds, machine.Instructions - before,
                (spi?.SkippedLoopInstructions ?? 0) - skippedBefore, allocated,
                options.Watches.Select(address => GuestRam.Read(machine, address)).ToArray(), fingerprint);
            if (scenario?.Screenshots.Contains(completed) == true || completed == count)
            {
                step++;
                if (output is not null && run == options.Repeat - 1)
                {
                    PngWriter.Write(Path.Combine(output, $"step-{step:D3}-frame-{completed:D5}.png"),
                        machine.Pixels, machine.PixelWidth, machine.PixelHeight);
                }
            }
            if (completed % FramesPerSecond == 0 || completed == count)
            {
                seconds.Add(new TraceSecond(seconds.Count, StateHash(machine), Hex(audio.GetCurrentHash()),
                    machine.Instructions, machine.Cycles, 0));
            }
        }
        repeated?.Complete();
        expected?.Complete();
        if (run == options.Repeat - 1 && options.ExportSave is string export)
        {
            using var file = new FileStream(export, FileMode.CreateNew, FileAccess.Write);
            file.Write(loaded.Session.CreateSaveContainer(0));
        }
        return new ReplayResult(controls.Name, scenario?.Name ?? "attract", loaded.Resumed, frames, seconds.ToArray(),
            spi?.LoopRecordings);
    }

    /// <summary>Without a script: press the profile's second button every three seconds and its first every 1.5 seconds.</summary>
    internal static void PressAttractButtons(IMachine machine, HandheldControls controls, int frame)
    {
        if (controls.ButtonCount > 1)
        {
            controls.SetButton(machine, 1, frame % 90 < 4);
        }
        if (controls.ButtonCount > 0)
        {
            controls.SetButton(machine, 0, frame % 45 >= 20 && frame % 45 < 24);
        }
    }

    private static string Inputs(ReplayScenario? scenario, int frame)
    {
        string actions = scenario is null ? "" : string.Join("+", scenario.Events.Where(input => input.Frame == frame)
            .Select(input => $"{input.Action}={input.Value}"));
        return actions.Length == 0 ? "-" : actions;
    }

    private static FrameRecord[] Fastest(FrameRecord[] best, FrameRecord[] frames)
    {
        return best.Zip(frames, (fastest, frame) => fastest with { Milliseconds = Math.Min(fastest.Milliseconds, frame.Milliseconds) }).ToArray();
    }

    /// <summary>Each second's host time: the sum of its frames' fastest times.</summary>
    private static TraceSecond[] HostTimes(TraceSecond[] seconds, FrameRecord[] frames)
    {
        return seconds.Select(second => second with
        {
            HostMilliseconds = (long)frames.Skip(second.Second * FramesPerSecond).Take(FramesPerSecond).Sum(frame => frame.Milliseconds)
        }).ToArray();
    }

    private static string StateHash(IMachine machine)
    {
        using var state = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        // Existing GPL951xx traces also cover the register words after its RAM.
        ReadOnlySpan<ushort> memory = machine is Gpl951xx spi ? spi.Bus.Memory.AsSpan(0, 0x8000) : GuestRam.Copy(machine);
        state.AppendData(MemoryMarshal.AsBytes(memory));
        state.AppendData(MemoryMarshal.AsBytes(machine.Pixels.AsSpan()));
        return Hex(state.GetCurrentHash());
    }

    private static string Hex(byte[] hash)
    {
        return Convert.ToHexString(hash, 0, 8);
    }
}
