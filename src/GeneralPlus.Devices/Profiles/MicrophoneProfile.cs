// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>A microphone that feeds the ADC a constant sample while held and silence otherwise.</summary>
public sealed class MicrophoneProfile
{
    /// <summary>Nonzero signed 16-bit ADC sample presented while the microphone input is held.</summary>
    public short? Level { get; init; }
}
