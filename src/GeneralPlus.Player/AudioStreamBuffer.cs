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
    private const int TransitionFrames = 128;
    private const int PrebufferSamples = PcmFormat.SampleRate * PcmFormat.Channels * 80 / 1000;
    private const int CapacitySamples = PcmFormat.SampleRate * PcmFormat.Channels * 250 / 1000;
    private readonly Lock _gate = new();
    private readonly short[] _samples = new short[CapacitySamples];
    private int _start;
    private int _count;
    private bool _primed;
    private int _transitionPosition = TransitionFrames;
    private int _transitionLeft;
    private int _transitionRight;
    private int _lastLeft;
    private int _lastRight;
    private long _underruns;

    /// <summary>How often the device ran out of sound while playing.</summary>
    public long Underruns => Interlocked.Read(ref _underruns);

    /// <summary>Queue interleaved stereo samples; when they do not fit, what is queued is dropped first.</summary>
    public void Write(ReadOnlySpan<short> samples)
    {
        if (samples.Length % PcmFormat.Channels != 0 || samples.Length > CapacitySamples)
        {
            throw new ArgumentException("Sound must be complete stereo frames that fit the buffer.", nameof(samples));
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

    /// <summary>Fill <paramref name="destination"/> with complete stereo frames of sound or silence.</summary>
    public void Read(Span<short> destination)
    {
        if (destination.Length % PcmFormat.Channels != 0)
        {
            throw new ArgumentException("Sound must be read in complete stereo frames.", nameof(destination));
        }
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
                _transitionLeft = _lastLeft;
                _transitionRight = _lastRight;
            }
            int received = Math.Min(destination.Length, _count);
            for (int index = 0; index < received; index += 2)
            {
                int left = _samples[_start];
                int right = _samples[_start + 1];
                _start = (_start + 2) % CapacitySamples;
                if (_transitionPosition < TransitionFrames)
                {
                    left = Blend(_transitionLeft, left, _transitionPosition);
                    right = Blend(_transitionRight, right, _transitionPosition);
                    _transitionPosition++;
                }
                WriteFrame(destination[index..], left, right);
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
        int left = _lastLeft;
        int right = _lastRight;
        for (int index = 0; index < destination.Length; index += 2)
        {
            int position = Math.Min(index / 2 + 1, TransitionFrames);
            WriteFrame(destination[index..], Blend(left, 0, position), Blend(right, 0, position));
        }
    }

    private void WriteFrame(Span<short> frame, int left, int right)
    {
        frame[0] = (short)left;
        frame[1] = (short)right;
        _lastLeft = left;
        _lastRight = right;
    }

    private static int Blend(int from, int to, int position)
    {
        return (from * (TransitionFrames - position) + to * position) / TransitionFrames;
    }
}
