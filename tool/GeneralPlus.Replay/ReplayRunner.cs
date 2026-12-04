// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Diagnostics;

namespace GeneralPlus.Replay;

internal sealed class ReplayRunner(ReplayOptions options)
{
    public HandheldControls? Controls { get; private set; }
    public bool Resumed { get; private set; }
    public string ScenarioName { get; private set; } = "";

    public IReadOnlyList<FrameRecord> Run()
    {
        string[] outputNames = ["run.json", "metadata.json", "report.json", "frames.csv", "frames.jsonl", "frames.jsonl.gz"];
        OutputProtection.EnsureDistinct(outputNames.Select(name => Path.Combine(options.Output, name)),
            [options.Rom, options.Boot, options.Save, options.Script, options.Expect]);
        Directory.CreateDirectory(options.Output);
        File.WriteAllText(Path.Combine(options.Output, "report.json"), DiagnosticJson.Serialize(new { Version = 1, Passed = false, Status = "running" }));
        RunEnvironment.Write(options.Output);
        ReplayScenario? declared = File.ReadAllText(options.Script).TrimStart().StartsWith('{')
            ? DiagnosticJson.Deserialize<ReplayScenario>(File.ReadAllText(options.Script)) : null;
        string? save = options.Save ?? (declared?.InitialSave is string initial
            ? Path.GetFullPath(initial, Path.GetDirectoryName(Path.GetFullPath(options.Script))!) : null);
        string profile = options.Profile == "auto" ? declared?.Profile ?? "auto" : options.Profile;
        string archive = Path.Combine(options.Output, "frames.jsonl.gz");
        if (options.Expect is not null && Path.GetFullPath(options.Expect).Equals(Path.GetFullPath(archive), StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Output must be separate from the baseline directory.");
        }
        FrameRecord[]? best = null;
        for (int run = 0; run < options.Repeat; run++)
        {
            var loaded = new DiagnosticSession(options.Rom, options.Boot, save, profile, options.Profiles);
            PersistentSession session = loaded.Session;
            var machine = session.Machine;
            Controls = loaded.Controls;
            Resumed = loaded.Resumed;
            ReplayScenario scenario = ScenarioFile.Read(options.Script, Controls);
            ScenarioName = scenario.Name;
            TraceMetadata metadata = TraceMetadata.Create(options.Rom, options.Boot, save, Controls, options.Script);
            metadata.Validate(scenario);
            if (scenario.InitialSave is not null && !Resumed)
            {
                throw new InvalidDataException("Recorded scenarios require their initial running checkpoint.");
            }
            File.WriteAllText(Path.Combine(options.Output, "metadata.json"), DiagnosticJson.Serialize(metadata));
            var inputs = new DeviceInputs(machine, Controls);
            var playback = new ScenarioPlayback(scenario, inputs);
            using var history = new HardwareHistory(machine);
            using FrameTraceWriter? writer = run == 0 && (options.Diagnostics || options.Repeat > 1) ? new(archive, metadata) : null;
            using FrameVerifier? repeated = run > 0 ? new(archive, metadata, Path.Combine(options.Output, "divergence")) : null;
            using FrameVerifier? expected = options.Expect is null ? null : new(options.Expect, metadata, Path.Combine(options.Output, "divergence"));
            var frames = new FrameRecord[scenario.Frames];
            int step = 0;
            for (int frame = 0; frame < scenario.Frames; frame++)
            {
                playback.BeforeFrame(frame);
                ulong before = machine.Instructions;
                long started = Stopwatch.GetTimestamp();
                machine.RunFrame();
                double milliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                bool full = writer is not null || repeated is not null || expected is not null;
                FrameSnapshot? snapshot = full ? FrameSnapshot.Capture(machine, frame + 1, history) : null;
                FrameFingerprint fingerprint = snapshot?.Fingerprint ?? FrameFingerprint.Capture(machine, frame + 1);
                writer?.Write(snapshot!);
                repeated?.Check(snapshot!);
                expected?.Check(snapshot!);
                foreach (ScenarioAssertion check in scenario.Assertions.Where(check => check.Frame == frame + 1))
                {
                    string? failure = AssertionEvaluator.Check(check, machine, fingerprint, Resumed);
                    if (failure is not null)
                    {
                        DivergenceReport.Write(Path.Combine(options.Output, "divergence"), null,
                            snapshot ?? FrameSnapshot.Capture(machine, frame + 1, history), failure);
                        throw new VerificationException(failure);
                    }
                }
                string actions = string.Join("+", scenario.Events.Where(input => input.Frame == frame)
                    .Select(input => input.Action + "=" + input.Value));
                frames[frame] = new FrameRecord(frame, step, actions.Length == 0 ? "-" : actions, milliseconds,
                    machine.Instructions - before, options.Watches.Select(address => machine.Bus.Memory[address]).ToArray(), fingerprint);
                if (scenario.Screenshots.Contains(frame + 1) || frame + 1 == scenario.Frames)
                {
                    step++;
                    if (run == options.Repeat - 1)
                    {
                        PngWriter.Write(Path.Combine(options.Output, $"step-{step:D3}-frame-{frame + 1:D5}.png"),
                            machine.Pixels, machine.PixelWidth, machine.PixelHeight);
                    }
                }
            }
            repeated?.Complete();
            expected?.Complete();
            if (best is null)
            {
                best = frames;
            }
            else
            {
                for (int index = 0; index < best.Length; index++)
                {
                    best[index] = best[index] with { Milliseconds = Math.Min(best[index].Milliseconds, frames[index].Milliseconds) };
                }
            }
            if (run == options.Repeat - 1 && options.ExportSave is string export)
            {
                using var file = new FileStream(export, FileMode.CreateNew, FileAccess.Write);
                file.Write(session.CreateSaveContainer(0));
            }
        }
        return best!;
    }
}
