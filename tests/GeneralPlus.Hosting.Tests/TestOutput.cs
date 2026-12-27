// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Hosting.Tests;

/// <summary>Picture, sound and events of a host under test, written by its emulation thread.</summary>
internal sealed class TestOutput : IVideoOutput, IAudioOutput, IEmulatorEvents
{
    private volatile int _pictures;
    private volatile bool _playing;
    private volatile int _samples;
    private volatile bool _disposed;
    private volatile int _loudest;
    private volatile int _discards;
    private volatile string? _stopped;
    private volatile string? _status;
    private volatile string? _size;

    public int Pictures => _pictures;

    public bool Playing => _playing;

    /// <summary>Samples in the last frame of sound.</summary>
    public int Samples => _samples;

    /// <summary>The largest amplitude written since it was last set.</summary>
    public int Loudest
    {
        get => _loudest;
        set => _loudest = value;
    }

    public int Discards => _discards;

    public bool Disposed => _disposed;

    public string? Stopped => _stopped;

    public string? Size => _size;

    /// <summary>Called once, on the emulation thread between two frames.</summary>
    public Action? BetweenFrames { get; set; }

    public void Present(ReadOnlySpan<uint> pixels, int width, int height)
    {
        if (pixels.Length == width * height)
        {
            Interlocked.Increment(ref _pictures);
        }
        Action? once = BetweenFrames;
        BetweenFrames = null;
        once?.Invoke();
    }

    public void Play() => _playing = true;

    public void Pause() => _playing = false;

    public void Discard() => Interlocked.Increment(ref _discards);

    public void Write(ReadOnlySpan<short> samples)
    {
        foreach (short sample in samples)
        {
            _loudest = Math.Max(_loudest, Math.Abs((int)sample));
        }
        _samples = samples.Length;
    }

    public void Dispose() => _disposed = true;

    /// <summary>What the player was told last.</summary>
    public string? Status => _status;

    public void OnStatus(string text) => _status = text;

    public void OnStopped(string reason) => _stopped = reason;

    public void OnStats(EmulatorStats stats)
    {
    }

    public void OnLinkStatus(LinkStatus status)
    {
    }

    public void OnTurnedOver(bool turnedOver)
    {
    }

    public void OnCardReader(bool on)
    {
    }

    public void OnController(ControllerState state)
    {
    }

    public void OnControllerConnected(bool connected)
    {
    }

    public void OnScreenSize(int width, int height) => _size = $"{width}x{height}";
}
