// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Hosting.Tests;

/// <summary>Picture, sound and events of a host under test, written by its emulation thread.</summary>
internal sealed class TestOutput : IVideoOutput, IAudioOutput, IEmulatorEvents
{
    private volatile int _pictures;
    private volatile bool _playing;
    private volatile int _samples;
    private volatile bool _disposed;
    private volatile string? _stopped;
    private volatile string? _size;

    public int Pictures => _pictures;

    public bool Playing => _playing;

    /// <summary>Samples in the last frame of sound.</summary>
    public int Samples => _samples;

    public bool Disposed => _disposed;

    public string? Stopped => _stopped;

    public string? Size => _size;

    public void Present(ReadOnlySpan<uint> pixels, int width, int height)
    {
        if (pixels.Length == width * height)
        {
            Interlocked.Increment(ref _pictures);
        }
    }

    public void Play() => _playing = true;

    public void Pause() => _playing = false;

    public void Discard()
    {
    }

    public void Write(ReadOnlySpan<short> samples) => _samples = samples.Length;

    public void Dispose() => _disposed = true;

    public void OnStatus(string text)
    {
    }

    public void OnStopped(string reason) => _stopped = reason;

    public void OnStats(EmulatorStats stats)
    {
    }

    public void OnScreenSize(int width, int height) => _size = $"{width}x{height}";
}
