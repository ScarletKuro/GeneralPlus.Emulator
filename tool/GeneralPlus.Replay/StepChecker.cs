// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951xx;
using GeneralPlus.Devices;
using GeneralPlus.Diagnostics;
using GeneralPlus.Diagnostics.Scenarios;
using GeneralPlus.Diagnostics.Traces;

namespace GeneralPlus.Replay;

/// <summary>
/// Runs a second machine beside the replay one instruction at a time, as
/// <see cref="Gpl951xx.StepInstruction"/> executes literally, and compares it
/// with the replayed machine after every frame: machine time, the frame's
/// audio and the complete checkpoint.
/// </summary>
/// <remarks>
/// <see cref="Gpl951xx.RunFrame"/> fast-forwards loops and executes decoded
/// blocks; both must leave exactly the state of executing every instruction.
/// A difference names the first frame where they part. Stepping is many
/// times slower than running.
/// </remarks>
internal sealed class StepChecker
{
    private readonly Gpl951xx _machine;
    private readonly HandheldControls _controls;
    private readonly ScenarioPlayback? _playback;

    public StepChecker(ReplayOptions options)
    {
        var loaded = new DiagnosticSession(options.Rom, options.Boot, options.Save, options.Profile, options.Profiles);
        _machine = loaded.Session.Machine;
        _controls = loaded.Controls;
        if (options.Script is not null)
        {
            _playback = new ScenarioPlayback(ScenarioFile.Read(options.Script, _controls), new DeviceInputs(_machine, _controls));
        }
    }

    /// <summary>Steps through <paramref name="frame"/> with the same input and compares the result with <paramref name="replayed"/>.</summary>
    /// <exception cref="VerificationException">The stepped machine differs.</exception>
    public void Check(int frame, Gpl951xx replayed)
    {
        if (_playback is null)
        {
            ReplayRunner.PressAttractButtons(_machine, _controls, frame);
        }
        else
        {
            _playback.BeforeFrame(frame);
        }
        while (_machine.Cycles < replayed.Cycles)
        {
            _machine.StepInstruction();
        }
        string? difference = _machine.Cycles != replayed.Cycles ? "machine time"
            : !_machine.Audio.SequenceEqual(replayed.Audio) ? "audio output"
            : !_machine.CreateCheckpoint().AsSpan().SequenceEqual(replayed.CreateCheckpoint()) ? "machine state"
            : null;
        if (difference is not null)
        {
            throw new VerificationException($"Instruction-stepped execution differs in {difference} after frame {frame + 1}.");
        }
    }
}
