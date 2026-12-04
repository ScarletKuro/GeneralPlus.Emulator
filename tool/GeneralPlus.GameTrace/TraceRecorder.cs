// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using GeneralPlus.Core.Hardware;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Diagnostics;

namespace GeneralPlus.GameTrace;

/// <summary>
/// Runs a game with a fixed input script and fingerprints RAM, the frame
/// buffer, the audio stream and machine time after every emulated second.
/// Identical fingerprints show two builds emulate identically.
/// </summary>
internal static class TraceRecorder
{
    private const int FramesPerSecond = 30;

    public static IEnumerable<TraceSecond> Record(TraceOptions options)
    {
        ReplayScenario? declared = options.Script is not null && File.ReadAllText(options.Script).TrimStart().StartsWith('{')
            ? DiagnosticJson.Deserialize<ReplayScenario>(File.ReadAllText(options.Script)) : null;
        string? save = options.Save ?? (declared?.InitialSave is string initial
            ? Path.GetFullPath(initial, Path.GetDirectoryName(Path.GetFullPath(options.Script!))!) : null);
        string profile = options.Profile == "auto" ? declared?.Profile ?? "auto" : options.Profile;
        var loaded = new DiagnosticSession(options.Rom, options.Boot, save, profile);
        HandheldControls controls = loaded.Controls;
        Gpl951xx machine = loaded.Session.Machine;
        ReplayScenario? scenario = options.Script is null ? null : ScenarioFile.Read(options.Script, controls);
        TraceMetadata metadata = TraceMetadata.Create(options.Rom, options.Boot, save, controls, options.Script);
        if (scenario is not null)
        {
            metadata.Validate(scenario);
            if (scenario.InitialSave is not null && !loaded.Resumed)
            {
                throw new InvalidDataException("Recorded scenario requires its initial checkpoint.");
            }
        }
        ScenarioPlayback? playback = scenario is null ? null : new(scenario, new DeviceInputs(machine, controls));
        string? archive = options.Diagnostics is null ? null : Path.Combine(options.Diagnostics, "frames.jsonl.gz");
        if (options.Diagnostics is not null)
        {
            OutputProtection.EnsureDistinct(new[] { "frames.jsonl.gz", "run.json" }.Select(name => Path.Combine(options.Diagnostics, name)),
                [options.Rom, options.Boot, save, options.Script, options.Expect, options.ExpectFrames, options.Output]);
            Directory.CreateDirectory(options.Diagnostics);
            RunEnvironment.Write(options.Diagnostics);
        }
        if (archive is not null && options.ExpectFrames is not null
            && Path.GetFullPath(archive).Equals(Path.GetFullPath(options.ExpectFrames), StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Diagnostic output must be separate from the baseline.");
        }
        using FrameVerifier? verifier = options.ExpectFrames is null ? null : new(options.ExpectFrames, metadata,
            Path.Combine(options.Diagnostics ?? Path.GetDirectoryName(Path.GetFullPath(options.Output ?? "trace.trace"))!, "divergence"));
        using FrameTraceWriter? writer = archive is null ? null : new(archive, metadata);
        using HardwareHistory? history = writer is not null || verifier is not null ? new(machine) : null;
        int frames = scenario?.Frames ?? checked(options.Seconds * FramesPerSecond);

        using var audio = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var stopwatch = new Stopwatch();
        for (int second = 0; second * FramesPerSecond < frames; second++)
        {
            stopwatch.Restart();
            for (int frame = 0; frame < FramesPerSecond && second * FramesPerSecond + frame < frames; frame++)
            {
                int absolute = second * FramesPerSecond + frame;
                if (playback is null)
                {
                    PressScriptedButtons(machine, controls, absolute);
                }
                else
                {
                    playback.BeforeFrame(absolute);
                }
                machine.RunFrame();
                audio.AppendData(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(machine.Audio)));
                stopwatch.Stop();
                if (writer is not null || verifier is not null || scenario?.Assertions.Any(check => check.Frame == absolute + 1) == true)
                {
                    FrameSnapshot snapshot = FrameSnapshot.Capture(machine, absolute + 1, history);
                    writer?.Write(snapshot);
                    verifier?.Check(snapshot);
                    if (scenario is not null)
                    {
                        foreach (ScenarioAssertion check in scenario.Assertions.Where(check => check.Frame == absolute + 1))
                        {
                            string? failure = AssertionEvaluator.Check(check, machine, snapshot.Fingerprint, loaded.Resumed);
                            if (failure is not null)
                            {
                                DivergenceReport.Write(Path.Combine(options.Diagnostics ?? "artifacts/trace", "divergence"), null, snapshot, failure);
                                throw new VerificationException(failure);
                            }
                        }
                    }
                }
                stopwatch.Start();
            }
            long host = stopwatch.ElapsedMilliseconds;
            yield return new TraceSecond(second, StateHash(machine), Hex(audio.GetCurrentHash()),
                machine.Instructions, machine.Cycles, host);
        }
        verifier?.Complete();
    }

    /// <summary>Press the profile's second button every three seconds and its first every 1.5 seconds.</summary>
    private static void PressScriptedButtons(Gpl951xx machine, HandheldControls controls, int frame)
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

    private static string StateHash(Gpl951xx machine)
    {
        using var state = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        state.AppendData(MemoryMarshal.AsBytes(machine.Bus.Memory.AsSpan(0, 0x8000)));
        state.AppendData(MemoryMarshal.AsBytes(machine.Pixels.AsSpan()));
        return Hex(state.GetCurrentHash());
    }

    private static string Hex(byte[] hash)
    {
        return Convert.ToHexString(hash, 0, 8);
    }
}
