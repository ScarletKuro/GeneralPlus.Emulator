// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Peripherals.Sound;

/// <summary>
/// Records each sound source of a running machine apart, at the volume it has in the output.
/// All tracks are interleaved stereo at <see cref="PcmFormat.SampleRate"/> and equally long.
/// </summary>
public sealed class SoundRecorder
{
    private const int Channels = 32;
    private const int SoftwareSource = Channels;
    private const int DacSource = Channels + 1;
    private readonly (int Left, int Right)[] _levels = new (int, int)[Channels];
    private readonly List<short>?[] _tracks = new List<short>?[Channels + 2];
    private readonly List<short> _mix = [];
    private readonly List<SoundNote> _notes = [];
    private double _gain;
    private (int Left, int Right) _software;

    /// <summary>Stereo samples recorded so far.</summary>
    public int Samples => _mix.Count / 2;

    /// <summary>What the machine played.</summary>
    public IReadOnlyList<short> Mix => _mix;

    /// <summary>The channels started, in order of time.</summary>
    public IReadOnlyList<SoundNote> Notes => _notes;

    /// <summary>What firmware or DMA sent straight to the DACs, or null if that was silent.</summary>
    public IReadOnlyList<short>? Dac => _tracks[DacSource];

    /// <summary>What firmware added to the sound processor's output, or null if that was silent.</summary>
    public IReadOnlyList<short>? Software => _tracks[SoftwareSource];

    /// <summary>A channel alone, or null if it was silent.</summary>
    /// <param name="channel">Channel number, 0 to 31.</param>
    public IReadOnlyList<short>? Channel(int channel)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(channel);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(channel, Channels);
        return _tracks[channel];
    }

    internal void StartNote(SoundChannel channel) => _notes.Add(new SoundNote(Samples, channel));

    /// <summary>A channel's part of the mix, before the output volume.</summary>
    internal void SetLevel(int channel, int left, int right) => _levels[channel] = (left, right);

    /// <summary>The volume from the mix to the output, and what firmware adds after it.</summary>
    internal void SetOutput(double gain, int softwareLeft, int softwareRight)
    {
        _gain = gain;
        _software = (softwareLeft, softwareRight);
    }

    /// <summary>Completes an output sample.</summary>
    internal void EndSample(int dacLeft, int dacRight, int left, int right)
    {
        for (int channel = 0; channel < Channels; channel++)
        {
            Add(channel, _levels[channel].Left * _gain, _levels[channel].Right * _gain);
        }
        Add(SoftwareSource, _software.Left, _software.Right);
        Add(DacSource, dacLeft, dacRight);
        _mix.Add(Clamp(left));
        _mix.Add(Clamp(right));
    }

    // A track starts with its first sound; silence before it is filled in then.
    private void Add(int source, double left, double right)
    {
        List<short>? track = _tracks[source];
        if (track is null)
        {
            if (left == 0 && right == 0)
            {
                return;
            }
            track = [.. new short[_mix.Count]];
            _tracks[source] = track;
        }
        track.Add(Clamp(left));
        track.Add(Clamp(right));
    }

    private static short Clamp(double sample) => (short)Math.Clamp(Math.Round(sample), short.MinValue, short.MaxValue);
}
