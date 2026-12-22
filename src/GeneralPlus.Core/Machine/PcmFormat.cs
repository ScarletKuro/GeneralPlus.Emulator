// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Machine;

/// <summary>The format of every machine's <see cref="IMachine.Audio"/>: interleaved stereo, 16 bits.</summary>
public static class PcmFormat
{
    /// <summary>Samples per second and channel.</summary>
    public const int SampleRate = 48000;

    /// <summary>Interleaved channels: left, then right.</summary>
    public const int Channels = 2;

    /// <summary>Bytes of one sample for all channels.</summary>
    public const int BytesPerFrame = Channels * sizeof(short);
}
