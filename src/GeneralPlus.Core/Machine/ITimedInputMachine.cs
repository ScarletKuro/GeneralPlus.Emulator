// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Machine;

/// <summary>
/// A machine that runs a host callback on a fixed clock inside each frame, for
/// inputs that change pins faster than once per frame.
/// </summary>
public interface ITimedInputMachine : IMachine
{
    /// <summary>Rate of <see cref="IMachine.Cycles"/>.</summary>
    ulong CyclesPerSecond { get; }

    /// <summary>
    /// Callback run on each 48 kHz input sample tick with the tick's machine
    /// time; null when nothing needs it. The callback may remove itself.
    /// </summary>
    Action<ulong>? SampleInputs { get; set; }

    /// <summary>
    /// Machine time before which <see cref="SampleInputs"/> changes nothing the
    /// machine can observe. Every tick from then on is an event for the CPU, which
    /// ends skipped waits; 0 makes every tick one. The callback runs on earlier
    /// ticks too. Reset and a restored checkpoint return it to 0.
    /// </summary>
    ulong InputsRestUntil { get; set; }
}
