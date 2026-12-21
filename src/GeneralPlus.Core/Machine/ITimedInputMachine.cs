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
    /// time; null when nothing needs it. A set callback makes every tick an
    /// event for the CPU. The callback may remove itself.
    /// </summary>
    Action<ulong>? SampleInputs { get; set; }
}
