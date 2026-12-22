// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Hosting;

/// <summary>A sound device playing the machine's samples. Only the emulation thread uses it.</summary>
public interface IAudioOutput : IDisposable
{
    /// <summary>Start or continue playing what is queued.</summary>
    void Play();

    /// <summary>Stop playing and keep what is queued.</summary>
    void Pause();

    /// <summary>Drop what is queued.</summary>
    void Discard();

    /// <summary>Queue a frame of sound without blocking: one channel, for every speaker to play, at <c>PcmFormat.SampleRate</c>.</summary>
    void Write(ReadOnlySpan<short> samples);
}
