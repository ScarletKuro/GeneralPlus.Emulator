// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Web.Interop;

namespace GeneralPlus.Web.Emulation;

/// <summary>
/// The page's side of the emulator: the state the interface shows, and the
/// commands it sends to the emulation worker (WorkerEmulator).
/// </summary>
internal sealed class EmulatorClient : IPageHost
{
    private const int InputCount = 8;
    private readonly int[] _inputSources = new int[InputCount];

    /// <summary>Raised when state shown on the page changes.</summary>
    public event Action? Changed;

    /// <summary>The open game's controls, resolved on the page as in the worker; null before a game opens.</summary>
    public HandheldControls? Controls { get; private set; }

    public bool Paused { get; private set; }

    public bool Muted { get; private set; }

    public bool Fullscreen { get; private set; }

    /// <summary>Emulated frames per second, measured each second; the hardware runs 30.</summary>
    public double FramesPerSecond { get; private set; }

    /// <summary>Emulated speed relative to the hardware.</summary>
    public double Speed => FramesPerSecond / 30;

    /// <summary>
    /// Mean worker milliseconds per emulated frame over the last second:
    /// emulation, audio and drawing. Above 33.3 the host cannot keep up.
    /// </summary>
    public double AverageFrameTime { get; private set; }

    /// <summary>The slowest frame of the last second, which the frame rate hides.</summary>
    public double WorstFrameTime { get; private set; }

    /// <summary>
    /// The longest time between the starts of two emulated frames in the last
    /// second; 33.3 ms when frames keep time. Longer gaps show as judder and
    /// late input.
    /// </summary>
    public double WorstGap { get; private set; }

    /// <summary>Garbage collections in the worker in the last second; each pauses a frame.</summary>
    public int Collections { get; private set; }

    /// <summary>Kilobytes the worker allocated per second, which drives collections.</summary>
    public double AllocatedKilobytes { get; private set; }

    public string? Error { get; private set; }

    public string? Status { get; private set; }

    public async Task OpenAsync(byte[] rom, DeviceProfileCatalog catalog)
    {
        ReleaseInputs();
        Error = null;
        string status = await PageBridge.OpenGame(rom);
        Controls = catalog.Resolve(rom, "auto");
        FramesPerSecond = 0;
        Status = status;
        Changed?.Invoke();
    }

    public void SetPaused(bool paused)
    {
        Paused = paused;
        PageBridge.SetPaused(paused);
        Changed?.Invoke();
    }

    public void SetMuted(bool muted)
    {
        Muted = muted;
        PageBridge.SetMuted(muted);
        Changed?.Invoke();
    }

    public void Save()
    {
        PageBridge.Save();
    }

    /// <summary>
    /// Continue the open game from a save container, such as one exported
    /// here or written by the desktop. A container for another game is
    /// refused with a JSException.
    /// </summary>
    public async Task ImportSaveAsync(byte[] container)
    {
        ReleaseInputs();
        Error = null;
        Status = await PageBridge.ImportSave(container);
        Changed?.Invoke();
    }

    /// <summary>Save and download the save container, in the desktop's .sav format.</summary>
    public Task ExportSaveAsync()
    {
        return PageBridge.ExportSave();
    }

    /// <summary>
    /// Press or release an input (a HandheldControls index). The keyboard and
    /// the on-screen buttons count separately, so either can hold it down.
    /// </summary>
    public void SetInput(int input, bool down)
    {
        if (Controls is null || input < 0 || input >= InputCount)
        {
            return;
        }
        bool wasDown = _inputSources[input] != 0;
        _inputSources[input] = Math.Max(0, _inputSources[input] + (down ? 1 : -1));
        bool isDown = _inputSources[input] != 0;
        if (isDown != wasDown)
        {
            PageBridge.SetInput(input, isDown);
        }
    }

    bool IPageHost.OnKey(string code, bool down, bool repeat)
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
        if (Controls is null)
        {
            return false;
        }
        int input = KeyboardMap.InputFor(code, Controls);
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

    void IPageHost.OnStatus(string text)
    {
        Status = text;
        Changed?.Invoke();
    }

    void IPageHost.OnInput(int input, bool down)
    {
        SetInput(input, down);
    }

    void IPageHost.OnFullscreenChanged(bool active)
    {
        Fullscreen = active;
        Changed?.Invoke();
    }

    void IPageHost.OnStopped(string reason)
    {
        Error = reason;
        Changed?.Invoke();
    }

    void IPageHost.OnStats(double framesPerSecond, double averageFrameTime, double worstFrameTime, double worstGap, int collections,
        double allocatedKilobytes)
    {
        FramesPerSecond = framesPerSecond;
        AverageFrameTime = averageFrameTime;
        WorstFrameTime = worstFrameTime;
        WorstGap = worstGap;
        Collections = collections;
        AllocatedKilobytes = allocatedKilobytes;
        Changed?.Invoke();
    }

    /// <summary>Release every held input before another game opens.</summary>
    private void ReleaseInputs()
    {
        for (int input = 0; input < InputCount; input++)
        {
            if (_inputSources[input] != 0)
            {
                _inputSources[input] = 0;
                PageBridge.SetInput(input, false);
            }
        }
    }
}
