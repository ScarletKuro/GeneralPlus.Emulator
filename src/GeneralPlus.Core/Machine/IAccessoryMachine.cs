// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.External;

namespace GeneralPlus.Core.Machine;

/// <summary>
/// A machine whose chip offers the inputs handheld accessories need besides
/// GPIO levels and timed samples: a microphone, touch channels, a motion sensor
/// and a power key.
/// </summary>
public interface IAccessoryMachine : ITimedInputMachine
{
    /// <summary>The signed level the microphone converts.</summary>
    short MicrophoneSample { get; set; }

    /// <summary>Capacitive channels touched, one bit each.</summary>
    ushort CapacitiveTouchMask { get; set; }

    /// <summary>The board's motion sensor, or null.</summary>
    MotionSensor? MotionSensor { get; }

    /// <summary>Change one board contact, keeping its level across a processor reset.</summary>
    void SetInputDefault(int port, int bit, bool high);

    /// <summary>Press or release the dedicated power key.</summary>
    void SetPowerKey(bool pressed);
}
