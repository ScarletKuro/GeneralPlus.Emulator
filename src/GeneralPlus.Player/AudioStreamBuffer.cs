// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Player;

/// <summary>
/// Sound between the emulation thread, which writes a frame at a time, and the audio
/// device, which reads small pieces. Playback starts once enough is queued to ride out
/// a late frame; running dry fades to silence instead of clicking.
/// </summary>
internal sealed class AudioStreamBuffer
{
    private const int TransitionSamples = 128;
    private const int PrebufferSamples = PcmFormat.SampleRate * 80 / 1000;
    private const int CapacitySamples = PcmFormat.SampleRate * 250 / 1000;
    private readonly Lock _gate = new();
    private readonly short[] _samples = new short[CapacitySamples];
    private int _start;
    private int _count;
    private bool _primed;
    private int _transitionPosition = TransitionSamples;
    private int _transitionFrom;
    private int _last;
    private long _underruns;

    /// <summary>How often the device ran out of sound while playing.</summary>
    public long Underruns => Interlocked.Read(ref _underruns);

    /// <summary>Queue samples; when they do not fit, what is queued is dropped first.</summary>
    public void Write(ReadOnlySpan<short> samples)
    {
        if (samples.Length > CapacitySamples)
        {
            throw new ArgumentException("Sound must fit the buffer.", nameof(samples));
        }
        lock (_gate)
        {
            if (_count + samples.Length > CapacitySamples)
            {
                Empty();
            }
            int end = (_start + _count) % CapacitySamples;
            int first = Math.Min(samples.Length, CapacitySamples - end);
            samples[..first].CopyTo(_samples.AsSpan(end));
            samples[first..].CopyTo(_samples);
            _count += samples.Length;
        }
    }

    /// <summary>Forget what is queued.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            Empty();
        }
    }

    /// <summary>Fill <paramref name="destination"/> with sound or silence.</summary>
    public void Read(Span<short> destination)
    {
        lock (_gate)
        {
            if (!_primed)
            {
                if (_count < PrebufferSamples)
                {
                    FillSilence(destination);
                    return;
                }
                _primed = true;
                _transitionPosition = 0;
                _transitionFrom = _last;
            }
            int received = Math.Min(destination.Length, _count);
            for (int index = 0; index < received; index++)
            {
                int sample = _samples[_start];
                _start = (_start + 1) % CapacitySamples;
                if (_transitionPosition < TransitionSamples)
                {
                    sample = Blend(_transitionFrom, sample, _transitionPosition);
                    _transitionPosition++;
                }
                destination[index] = (short)sample;
                _last = sample;
            }
            _count -= received;
            if (received < destination.Length)
            {
                Interlocked.Increment(ref _underruns);
                _primed = false;
                FillSilence(destination[received..]);
            }
        }
    }

    private void Empty()
    {
        _start = 0;
        _count = 0;
        _primed = false;
    }

    private void FillSilence(Span<short> destination)
    {
        int from = _last;
        for (int index = 0; index < destination.Length; index++)
        {
            _last = Blend(from, 0, Math.Min(index + 1, TransitionSamples));
            destination[index] = (short)_last;
        }
    }

    private static int Blend(int from, int to, int position)
    {
        return ((from * (TransitionSamples - position)) + (to * position)) / TransitionSamples;
    }
}
