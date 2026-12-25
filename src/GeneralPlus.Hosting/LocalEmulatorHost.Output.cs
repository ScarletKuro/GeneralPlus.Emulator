// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Peripherals.Sound;

namespace GeneralPlus.Hosting;

// Sound and picture of each frame; emulation thread only.
public abstract partial class LocalEmulatorHost
{
    private readonly SoundVolume _volume = new();
    private IAudioOutput? _audio;
    private bool _playing;
    private short[] _mono = [];
    // Read when a new interface starts, on its thread.
    private volatile Tuple<int, int>? _screenSize;

    private void SetPlaying(bool playing)
    {
        if (_playing == playing)
        {
            return;
        }
        _playing = playing;
        if (playing)
        {
            _audio?.Play();
        }
        else
        {
            _audio?.Pause();
            _volume.Rest();
        }
    }

    // Sound queued before a restart belongs to the old run, including when already paused.
    private void DiscardAudio()
    {
        SetPlaying(false);
        _audio?.Discard();
    }

    private void QueueAudio(IMachine machine)
    {
        ReadOnlySpan<short> stereo = CollectionsMarshal.AsSpan(machine.Audio);
        int frames = stereo.Length / PcmFormat.Channels;
        if (_muted)
        {
            _volume.Rest();
            return;
        }
        if (frames == 0)
        {
            return;
        }
        if (_mono.Length < frames)
        {
            _mono = new short[frames];
        }
        Span<short> mono = _mono.AsSpan(0, frames);
        AudioOutput.MixMono(stereo, mono);
        _volume.Apply(mono);
        _audio?.Write(mono);
    }

    private void Present(IMachine machine)
    {
        int width = machine.PixelWidth;
        int height = machine.PixelHeight;
        if (_screenSize is not { } size || size.Item1 != width || size.Item2 != height)
        {
            _screenSize = Tuple.Create(width, height);
            _events?.OnScreenSize(width, height);
        }
        _video.Present(machine.Pixels.AsSpan(0, width * height), width, height);
    }
}
