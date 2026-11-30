// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Audio;
using NAudio.Wave;

namespace GeneralPlus.Desktop;

internal sealed class AudioPlayer : IDisposable
{
    private readonly AudioStreamBuffer _buffer;
    private readonly WaveOutEvent _output;
    private readonly bool _stereo;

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

    public void Submit(List<short> samples)
    {
        short[] output = samples.ToArray();
        if (!_stereo)
        {
            AudioOutput.CenterMono(output);
        }
        byte[] bytes = new byte[output.Length * 2];
        Buffer.BlockCopy(output, 0, bytes, 0, bytes.Length);
        SamplesSubmitted += output.Length;
        NonzeroSamples += output.Count(sample => sample != 0);
        _buffer.AddSamples(bytes);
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
