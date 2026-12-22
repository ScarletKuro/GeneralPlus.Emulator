// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Machine;
using NAudio.Wave;

namespace GeneralPlus.Desktop;

internal sealed class AudioStreamBuffer : IWaveProvider
{
    private const int TransitionFrames = 128;
    private const int PrebufferBytes = PcmFormat.SampleRate * PcmFormat.BytesPerFrame * 120 / 1000;
    private readonly Lock _gate = new();
    private readonly BufferedWaveProvider _buffer;
    private bool _primed;
    private int _transitionPosition = TransitionFrames;
    private int _transitionLeft;
    private int _transitionRight;
    private int _lastLeft;
    private int _lastRight;
    private long _underruns;

    public WaveFormat WaveFormat => _buffer.WaveFormat;
    public long Underruns => Interlocked.Read(ref _underruns);

    public AudioStreamBuffer()
    {
        _buffer = new BufferedWaveProvider(new WaveFormat(PcmFormat.SampleRate, 16, PcmFormat.Channels))
        {
            BufferDuration = TimeSpan.FromMilliseconds(250),
            ReadFully = false
        };
    }

    /// <summary>Copy the first <paramref name="count"/> bytes of <paramref name="samples"/> into the buffer.</summary>
    public void AddSamples(byte[] samples, int count)
    {
        if ((uint)count > (uint)samples.Length || count % WaveFormat.BlockAlign != 0)
        {
            throw new ArgumentException("Audio submissions must contain complete stereo frames.", nameof(samples));
        }
        lock (_gate)
        {
            if (count > _buffer.BufferLength)
            {
                throw new ArgumentException("An audio submission exceeds the buffer capacity.", nameof(samples));
            }
            if (_buffer.BufferedBytes + count > _buffer.BufferLength)
            {
                _buffer.ClearBuffer();
                _primed = false;
            }
            _buffer.AddSamples(samples, 0, count);
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _buffer.ClearBuffer();
            _primed = false;
        }
    }

    public int Read(byte[] buffer, int offset, int count)
    {
        if (count % WaveFormat.BlockAlign != 0)
        {
            throw new ArgumentException("Audio reads must contain complete stereo frames.", nameof(count));
        }
        lock (_gate)
        {
            Span<byte> destination = buffer.AsSpan(offset, count);
            if (!_primed)
            {
                if (_buffer.BufferedBytes < PrebufferBytes)
                {
                    FillSilence(destination);
                    return count;
                }
                _primed = true;
                _transitionPosition = 0;
                _transitionLeft = _lastLeft;
                _transitionRight = _lastRight;
            }

            int received = _buffer.Read(buffer, offset, count);
            for (int index = 0; index < received; index += 4)
            {
                int left = BinaryPrimitives.ReadInt16LittleEndian(destination.Slice(index));
                int right = BinaryPrimitives.ReadInt16LittleEndian(destination.Slice(index + 2));
                if (_transitionPosition < TransitionFrames)
                {
                    left = Blend(_transitionLeft, left, _transitionPosition);
                    right = Blend(_transitionRight, right, _transitionPosition);
                    _transitionPosition++;
                }
                WriteFrame(destination.Slice(index), left, right);
            }
            if (received < count)
            {
                _underruns++;
                _primed = false;
                FillSilence(destination.Slice(received));
            }
            return count;
        }
    }

    private void FillSilence(Span<byte> destination)
    {
        int left = _lastLeft;
        int right = _lastRight;
        for (int index = 0; index < destination.Length; index += 4)
        {
            int position = Math.Min(index / 4 + 1, TransitionFrames);
            WriteFrame(destination.Slice(index), Blend(left, 0, position), Blend(right, 0, position));
        }
    }

    private void WriteFrame(Span<byte> frame, int left, int right)
    {
        BinaryPrimitives.WriteInt16LittleEndian(frame, (short)left);
        BinaryPrimitives.WriteInt16LittleEndian(frame.Slice(2), (short)right);
        _lastLeft = left;
        _lastRight = right;
    }

    private static int Blend(int from, int to, int position)
    {
        return (from * (TransitionFrames - position) + to * position) / TransitionFrames;
    }
}
