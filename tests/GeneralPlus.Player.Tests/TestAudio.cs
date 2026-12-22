// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Hosting;

namespace GeneralPlus.Player.Tests;

internal sealed class TestAudio : IAudioOutput
{
    private volatile bool _playing;

    public bool Playing => _playing;

    public void Play() => _playing = true;

    public void Pause() => _playing = false;

    public void Discard()
    {
    }

    public void Write(ReadOnlySpan<short> samples)
    {
    }

    public void Dispose() => _playing = false;
}
