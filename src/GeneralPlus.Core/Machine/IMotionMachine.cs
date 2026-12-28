// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.External;

namespace GeneralPlus.Core.Machine;

/// <summary>A machine whose board can carry a motion sensor.</summary>
public interface IMotionMachine : ITimedInputMachine
{
    /// <summary>The board's motion sensor, or null.</summary>
    MotionSensor? MotionSensor { get; }
}
