// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices;
using Android.Graphics;
using Android.Media;
using GeneralPlus.Core.Machine;
using AudioEncoding = Android.Media.Encoding;

namespace GeneralPlus.Mobile;

// Sound and picture of each frame.
internal sealed partial class AndroidEmulatorHost
{
    // Emulation thread only.
    private AudioTrack? _audio;
    private short[] _samples = [];
    private Bitmap? _frame;
    private int[] _pixels = [];

    // The frame's interleaved stereo samples, written without blocking.
    private void QueueAudio(IMachine machine, AudioTrack audio)
    {
        ReadOnlySpan<short> samples = CollectionsMarshal.AsSpan(machine.Audio);
        if (_muted || samples.IsEmpty)
        {
            return;
        }
        if (_samples.Length < samples.Length)
        {
            _samples = new short[samples.Length];
        }
        samples.CopyTo(_samples);
        audio.Write(_samples, 0, samples.Length, WriteMode.NonBlocking);
    }

    // The machine's ARGB words are Android's bitmap pixels.
    private void Present(IMachine machine)
    {
        int width = machine.PixelWidth;
        int height = machine.PixelHeight;
        if (_frame is null || _frame.Width != width || _frame.Height != height)
        {
            _frame?.Dispose();
            _frame = Bitmap.CreateBitmap(width, height, Bitmap.Config.Argb8888!)!;
            _pixels = new int[width * height];
            _events?.OnScreenSize(width, height);
        }
        Buffer.BlockCopy(machine.Pixels, 0, _pixels, 0, width * height * sizeof(int));
        _frame.SetPixels(_pixels, 0, width, 0, 0, width, height);
        _surface.Present(_frame);
    }

    private static AudioTrack CreateAudio()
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
