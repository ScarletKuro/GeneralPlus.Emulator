// SPDX-License-Identifier: GPL-2.0-or-later
using Android.Media;
using GeneralPlus.Core.Machine;
using GeneralPlus.Hosting;
using AudioEncoding = Android.Media.Encoding;

namespace GeneralPlus.Mobile;

/// <summary>Plays the machine's sound through an AudioTrack.</summary>
internal sealed class AudioTrackOutput : IAudioOutput
{
    private readonly AudioTrack _track = CreateTrack();
    private short[] _samples = [];

    public void Play() => _track.Play();

    public void Pause() => _track.Pause();

    public void Discard() => _track.Flush();

    public void Write(ReadOnlySpan<short> samples)
    {
        if (_samples.Length < samples.Length)
        {
            _samples = new short[samples.Length];
        }
        samples.CopyTo(_samples);
        _track.Write(_samples, 0, samples.Length, WriteMode.NonBlocking);
    }

    public void Dispose()
    {
        _track.Release();
        _track.Dispose();
    }

    private static AudioTrack CreateTrack()
    {
        int minimum = AudioTrack.GetMinBufferSize(PcmFormat.SampleRate, ChannelOut.Stereo, AudioEncoding.Pcm16bit);
        return new AudioTrack.Builder()
            .SetAudioAttributes(new AudioAttributes.Builder()
                .SetUsage(AudioUsageKind.Game)!
                .SetContentType(AudioContentType.Music)!
                .Build()!)
            .SetAudioFormat(new AudioFormat.Builder()
                .SetEncoding(AudioEncoding.Pcm16bit)!
                .SetSampleRate(PcmFormat.SampleRate)!
                .SetChannelMask(ChannelOut.Stereo)
                .Build()!)
            // Room for a few frames: a frame that runs late must not silence the sound.
            .SetBufferSizeInBytes(minimum * 4)
            .SetTransferMode(AudioTrackMode.Stream)
            .Build();
    }
}
