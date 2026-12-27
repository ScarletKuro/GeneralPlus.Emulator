// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Peripherals.Sound;

/// <summary>How a sound channel's samples are stored.</summary>
public enum SoundFormat
{
    /// <summary>Two unsigned eight-bit samples a word.</summary>
    Pcm8,

    /// <summary>One unsigned sixteen-bit sample a word.</summary>
    Pcm16,

    /// <summary>Four IMA ADPCM samples a word.</summary>
    Adpcm,

    /// <summary>ADPCM in blocks with a header each.</summary>
    Adpcm36
}
