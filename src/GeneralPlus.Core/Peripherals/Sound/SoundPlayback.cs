// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Peripherals.Sound;

/// <summary>Where a sound channel takes its samples from.</summary>
public enum SoundPlayback
{
    /// <summary>Firmware writes each sample to the channel's data register.</summary>
    Software,

    /// <summary>Memory, up to the end marker.</summary>
    Once,

    /// <summary>Memory, and from the loop address after each end marker.</summary>
    Loop
}
