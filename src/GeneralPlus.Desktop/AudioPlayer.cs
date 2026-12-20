// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Peripherals.Sound;
using System.Runtime.InteropServices;
using NAudio.Wave;

namespace GeneralPlus.Desktop;

internal sealed class AudioPlayer : IDisposable
{
    private readonly AudioStreamBuffer _buffer;
    private readonly WaveOutEvent _output;
    private readonly bool _stereo;
    private byte[] _pcm = [];

    public long SamplesSubmitted { get; private set; }
    public long NonzeroSamples { get; private set; }
    public long Underruns => _buffer.Underruns;

    public AudioPlayer(bool stereo)
    {
        _stereo = stereo;
        _buffer = new AudioStreamBuffer();
        _output = new WaveOutEvent
        {
            DesiredLatency = 60,
            NumberOfBuffers = 3
        };
        try
        {
            _output.Init(_buffer);
            _output.Play();
        }
        catch
        {
            _output.Dispose();
            throw;
        }
    }

    public void SetVolume(int volume, bool muted)
    {
        _output.Volume = muted ? 0 : volume / 100f;
    }

    /// <summary>Queue a frame of interleaved stereo samples. The buffer copies them, so one PCM array is reused.</summary>
    public void Submit(List<short> samples)
    {
        ReadOnlySpan<short> source = CollectionsMarshal.AsSpan(samples);
        int byteCount = source.Length * sizeof(short);
        if (_pcm.Length < byteCount)
        {
            _pcm = new byte[byteCount];
        }
        // 16-bit PCM in host byte order, as the wave format expects on little-endian hosts.
        Span<short> output = MemoryMarshal.Cast<byte, short>(_pcm.AsSpan(0, byteCount));
        source.CopyTo(output);
        if (!_stereo)
        {
            AudioOutput.CenterMono(output);
        }
        SamplesSubmitted += output.Length;
        NonzeroSamples += output.Length - output.Count((short)0);
        _buffer.AddSamples(_pcm, byteCount);
    }

    public void Clear()
    {
        _buffer.Clear();
    }

    public void Dispose()
    {
        _output.Stop();
        _output.Dispose();
    }
}
