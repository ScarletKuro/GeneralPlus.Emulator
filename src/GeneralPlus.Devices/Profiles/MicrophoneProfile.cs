// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>A simulated microphone supplying ADC samples or external sound-detector contacts.</summary>
public sealed class MicrophoneProfile
{
    /// <summary>Optional GPIO signals from an external sound detector.</summary>
    public InputSignal[] Signals { get; init; } = [];
    /// <summary>Optional nonzero signed 16-bit ADC sample presented while held.</summary>
    public short? Level { get; init; }
}
