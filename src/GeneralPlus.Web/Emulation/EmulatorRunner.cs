// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using GeneralPlus.Devices;
using GeneralPlus.Web.Interop;

namespace GeneralPlus.Web.Emulation;

/// <summary>
/// Runs the open session from animation frames: paces emulated frames,
/// applies input, presents video and audio and saves periodically.
/// </summary>
/// <remarks>
/// Everything runs on the browser's main thread; a heavy frame delays the
/// page by its duration.
/// </remarks>
internal sealed class EmulatorRunner : IBrowserHost
{
    // As the desktop: save every 30 emulated seconds.
    private const int FramesPerSave = 900;
    private const int InputCount = 8;
    private readonly FramePacer _pacer = new();
    private readonly int[] _inputSources = new int[InputCount];
    private uint[] _rgba = [];
    private short[] _audio = [];
    private int _framesSinceSave;
    private double _speedStarted = double.NaN;
    private int _speedFrames;
    private double _frameTimeTotal;
    private double _frameTimeWorst;
    private int _collectionsAtStart;
    private long _allocatedAtStart;

    /// <summary>Raised when status shown on the page changes.</summary>
    public event Action? Changed;

    public BrowserSession? Session { get; private set; }

    public bool Paused { get; private set; }

    public bool Muted { get; private set; }

    /// <summary>Emulated frames per second, measured each second; the hardware runs 30.</summary>
    public double FramesPerSecond { get; private set; }

    /// <summary>Emulated speed relative to the hardware.</summary>
    public double Speed => FramesPerSecond / 30;

    /// <summary>
    /// Mean host milliseconds per emulated frame over the last second:
    /// emulation, audio and drawing. Above 33.3 the host cannot keep up.
    /// </summary>
    public double AverageFrameTime { get; private set; }

    /// <summary>
    /// The slowest frame of the last second. The pacer catches up after a
    /// slow frame, so it shows hitches the frame rate hides.
    /// </summary>
    public double WorstFrameTime { get; private set; }

    /// <summary>Garbage collections in the last second; each pauses a frame.</summary>
    public int Collections { get; private set; }

    /// <summary>Kilobytes allocated per second on the page thread, which drives collections.</summary>
    public double AllocatedKilobytes { get; private set; }

    public string? Error { get; private set; }

    public string? Status { get; private set; }

    public async Task OpenAsync(byte[] rom, DeviceProfileCatalog catalog)
    {
        await SaveAsync();
        Session?.Close();
        Session = null;
        Error = null;
        Array.Clear(_inputSources);
        Session = await BrowserSession.OpenAsync(rom, catalog);
        Status = Session.Resumed
            ? Session.AdvancedSeconds > 0
                ? $"Resumed; the clock advanced {TimeSpan.FromSeconds(Session.AdvancedSeconds):g} for time away."
                : "Resumed."
            : "Started.";
        _framesSinceSave = 0;
        _pacer.Reset();
        Present();
        Changed?.Invoke();
    }

    public void SetPaused(bool paused)
    {
        Paused = paused;
        _pacer.Reset();
        _speedStarted = double.NaN;
        Changed?.Invoke();
    }

    public void SetMuted(bool muted)
    {
        Muted = muted;
        BrowserBridge.SetMuted(muted);
        Changed?.Invoke();
    }

    /// <summary>
    /// Press or release an input (a HandheldControls index). The keyboard and
    /// the on-screen buttons count separately, so either can hold it down.
    /// </summary>
    public void SetInput(int input, bool down)
    {
        if (Session is null || input < 0 || input >= InputCount)
        {
            return;
        }
        _inputSources[input] = Math.Max(0, _inputSources[input] + (down ? 1 : -1));
        Session.Controls.SetButton(Session.Machine, input, _inputSources[input] != 0);
    }

    public async Task SaveAsync()
    {
        if (Session is null)
        {
            return;
        }
        try
        {
            double blocked = await Session.SaveAsync();
            _framesSinceSave = 0;
            Status = $"Saved at {DateTime.Now:T} ({blocked:F0} ms).";
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or JSException)
        {
            Status = "Saving failed: " + exception.Message;
        }
        Changed?.Invoke();
    }

    void IBrowserHost.OnAnimationFrame(double now)
    {
        if (Session is null || Paused || Error is not null)
        {
            return;
        }
        if (!_pacer.FrameDue(now))
        {
            return;
        }
        try
        {
            long started = Stopwatch.GetTimestamp();
            Session.Machine.RunFrame();
            QueueAudio();
            Present();
            RecordFrameTime(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
        catch (Exception exception)
        {
            // An emulation fault stops the session; the page shows the reason.
            Error = exception.Message;
            Changed?.Invoke();
            return;
        }
        _framesSinceSave++;
        if (_framesSinceSave >= FramesPerSave)
        {
            _framesSinceSave = 0;
            _ = SaveAsync();
        }
        MeasureSpeed(now);
    }

    bool IBrowserHost.OnKey(string code, bool down, bool repeat)
    {
        if (code == "Space" || code == "KeyM")
        {
            if (down && !repeat)
            {
                if (code == "Space")
                {
                    SetPaused(!Paused);
                }
                else
                {
                    SetMuted(!Muted);
                }
            }
            return true;
        }
        if (Session is null)
        {
            return false;
        }
        int input = KeyboardMap.InputFor(code, Session.Controls);
        if (input < 0)
        {
            return false;
        }
        if (!repeat)
        {
            SetInput(input, down);
        }
        return true;
    }

    void IBrowserHost.OnPageHidden()
    {
        _ = SaveAsync();
    }

    private void RecordFrameTime(double milliseconds)
    {
        _frameTimeTotal += milliseconds;
        _frameTimeWorst = Math.Max(_frameTimeWorst, milliseconds);
    }

    /// <summary>Publish the frame rate and frame times once a second.</summary>
    private void MeasureSpeed(double now)
    {
        if (double.IsNaN(_speedStarted))
        {
            StartMeasurement(now);
            return;
        }
        _speedFrames++;
        double elapsed = now - _speedStarted;
        if (elapsed >= 1000)
        {
            FramesPerSecond = _speedFrames / (elapsed / 1000);
            AverageFrameTime = _frameTimeTotal / _speedFrames;
            WorstFrameTime = _frameTimeWorst;
            Collections = GC.CollectionCount(0) - _collectionsAtStart;
            AllocatedKilobytes = (GC.GetAllocatedBytesForCurrentThread() - _allocatedAtStart) / 1024.0 / (elapsed / 1000);
            StartMeasurement(now);
            Changed?.Invoke();
        }
    }

    private void StartMeasurement(double now)
    {
        _speedStarted = now;
        _speedFrames = 0;
        _frameTimeTotal = 0;
        _frameTimeWorst = 0;
        _collectionsAtStart = GC.CollectionCount(0);
        _allocatedAtStart = GC.GetAllocatedBytesForCurrentThread();
    }

    /// <summary>
    /// Queue the frame's audio as one channel, mixed as the desktop's centred
    /// mono (AudioOutput.CenterMono); the browser plays it in both ears.
    /// </summary>
    /// <remarks>Boards often drive one channel only, which would play in one ear.</remarks>
    private void QueueAudio()
    {
        ReadOnlySpan<short> stereo = CollectionsMarshal.AsSpan(Session!.Machine.Audio);
        int frames = stereo.Length / 2;
        if (Muted || frames == 0)
        {
            return;
        }
        if (_audio.Length < frames)
        {
            _audio = new short[frames];
        }
        Span<short> mono = _audio.AsSpan(0, frames);
        for (int frame = 0; frame < frames; frame++)
        {
            mono[frame] = (short)Math.Clamp(stereo[2 * frame] + stereo[2 * frame + 1], short.MinValue, short.MaxValue);
        }
        BrowserBridge.QueueAudio(MemoryMarshal.AsBytes(mono));
    }

    /// <summary>Convert the machine's ARGB pixels to the canvas's RGBA bytes and draw them.</summary>
    private void Present()
    {
        var machine = Session!.Machine;
        uint[] pixels = machine.Pixels;
        int count = machine.PixelWidth * machine.PixelHeight;
        if (_rgba.Length != count)
        {
            _rgba = new uint[count];
        }
        for (int index = 0; index < count; index++)
        {
            // Little-endian RGBA bytes read as a word are 0xAABBGGRR.
            uint pixel = pixels[index];
            _rgba[index] = (pixel & 0xff00ff00) | ((pixel >> 16) & 0xff) | ((pixel & 0xff) << 16);
        }
        BrowserBridge.DrawFrame(MemoryMarshal.AsBytes(_rgba.AsSpan()), machine.PixelWidth, machine.PixelHeight);
    }
}
