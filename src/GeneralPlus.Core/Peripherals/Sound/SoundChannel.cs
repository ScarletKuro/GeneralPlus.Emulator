// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Peripherals.Sound;

/// <summary>A sound channel as its registers describe it, for diagnostics.</summary>
public sealed record SoundChannel
{
    /// <summary>Channel number.</summary>
    public required int Number { get; init; }

    /// <summary>Whether it is playing.</summary>
    public required bool Playing { get; init; }

    /// <summary>How its samples are stored; a channel that stopped no longer tells ADPCM.</summary>
    public required SoundFormat Format { get; init; }

    /// <summary>Where its samples come from.</summary>
    public required SoundPlayback Playback { get; init; }

    /// <summary>Word address of the next sample.</summary>
    public required uint Address { get; init; }

    /// <summary>Word address it continues from after an end marker.</summary>
    public required uint LoopAddress { get; init; }

    /// <summary>Samples a second.</summary>
    public required double Rate { get; init; }

    /// <summary>Volume, 0 to 127.</summary>
    public required int Volume { get; init; }

    /// <summary>Balance, 0 (left) to 127 (right).</summary>
    public required int Pan { get; init; }

    /// <summary>Envelope level, 0 to 127.</summary>
    public required int Envelope { get; init; }

    /// <summary>Whether the envelope follows a table in memory instead of firmware.</summary>
    public required bool AutomaticEnvelope { get; init; }

    /// <summary>Whether it is fading out to stop.</summary>
    public required bool RampingDown { get; init; }
}
