// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.External;

namespace GeneralPlus.Core.Machine;

/// <summary>
/// A machine whose chip offers the inputs timed accessories need besides GPIO
/// levels: a sampling clock, a microphone, touch channels, a motion sensor and
/// a power key.
/// </summary>
public interface IAccessoryMachine : IMachine
{
    /// <summary>Rate of <see cref="IMachine.Cycles"/>.</summary>
    ulong CyclesPerSecond { get; }

    /// <summary>
    /// Callback run on each input sample tick with the tick's machine time, so
    /// accessories can change pins between frames; null when none needs it.
    /// </summary>
    Action<ulong>? SampleInputs { get; set; }

    /// <summary>The signed level the microphone converts.</summary>
    short MicrophoneSample { get; set; }

    /// <summary>Capacitive channels touched, one bit each.</summary>
    ushort CapacitiveTouchMask { get; set; }

    /// <summary>The board's motion sensor, or null.</summary>
    Sh3001? MotionSensor { get; }

    /// <summary>Change one board contact, keeping its level across a processor reset.</summary>
    void SetInputDefault(int port, int bit, bool high);

    /// <summary>Press or release the dedicated power key.</summary>
    void SetPowerKey(bool pressed);
}
