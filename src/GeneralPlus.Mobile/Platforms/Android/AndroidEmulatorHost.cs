// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.InteropServices;
using Android.Graphics;
using Android.Media;
using GeneralPlus.Compilation.IL;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Interface;
using GeneralPlus.Mobile.Emulation;
using AudioEncoding = Android.Media.Encoding;
using Path = System.IO.Path;

namespace GeneralPlus.Mobile;

/// <summary>
/// The Android host: the machine runs on its own thread in the app's process,
/// game code compiled to IL for the JIT, frames drawn on the native surface
/// behind the interface (<see cref="GameSurface"/>) and sound through
/// AudioTrack. Video and audio never pass through the WebView.
/// </summary>
/// <remarks>
/// Commands from the interface run on the emulation thread between frames,
/// so only that thread touches the machine. Input is latched under a lock
/// and applied at the start of each frame.
/// </remarks>
internal sealed partial class AndroidEmulatorHost : IEmulatorHost
{
    private const int FramesPerSecond = 30;
    // As the browser host: every 30 emulated seconds.
    private const int FramesPerSave = 900;
    private readonly GameSurface _surface;
    private readonly string _saveDirectory;
    private readonly Lock _gate = new();
    private readonly Queue<Action> _commands = new();
    private readonly AutoResetEvent _wake = new(false);
    private volatile IEmulatorEvents? _events;
    private DeviceProfileCatalog? _catalog;
    private ILBlockCompiler? _compiler;
    private int _inputs;

    // Emulation thread only.
    private AndroidSession? _session;
    private string _profile = "auto";
    private bool _compiledCode;
    private bool _paused;
    private bool _muted;
    private bool _stopped;
    private bool _background;
    private long _backgroundSince;
    private double _awayRemainder;
    private Thread? _thread;
    private int _appliedInputs;
    private int _framesSinceSave;
    private AudioTrack? _audio;
    private short[] _samples = [];
    private Bitmap? _frame;
    private int[] _pixels = [];

    public AndroidEmulatorHost(GameSurface surface)
    {
        _surface = surface;
        _saveDirectory = Path.Combine(FileSystem.AppDataDirectory, "saves");
    }

    /// <summary>The app's window is the screen.</summary>
    public bool FillsScreen => true;

    /// <summary>Android's picker would gray out files whose extensions have no MIME type.</summary>
    public bool FiltersFilesByExtension => false;

    public Task<HostStart> StartAsync(IEmulatorEvents events, bool compiledCode)
    {
        _events = events;
        if (_thread is not null)
        {
            // The interface was created again (the activity was recreated): the
            // emulation thread keeps running and reports to the new interface.
            SetCompiledCode(compiledCode);
            if (_frame is { } frame)
            {
                events.OnScreenSize(frame.Width, frame.Height);
            }
            return Task.FromResult(new HostStart(Catalog(), _compiler is not null, TakeLaunch()));
        }
        try
        {
            Directory.CreateDirectory(_saveDirectory);
            _catalog = DeviceProfileCatalog.Load(LoadProfiles());
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException)
        {
            throw new EmulatorHostException($"Device profiles could not be loaded: {exception.Message}", exception);
        }
        _compiler = ILBlockCompiler.Create();
        _compiledCode = compiledCode;
        _thread = new Thread(Run, 16 * 1024 * 1024)
        {
            IsBackground = true,
            Name = "Emulation",
            Priority = ThreadPriority.AboveNormal,
        };
        _thread.Start();
        return Task.FromResult(new HostStart(_catalog, _compiler is not null, TakeLaunch()));
    }

    public Task<string> OpenGameAsync(byte[] rom, string profile)
    {
        return RunAsync(() =>
        {
            SaveSession();
            Attach(OpenSession(rom, null, profile));
            _profile = profile;
            return WithCard(_session.StartStatus(), ReconnectCard());
        });
    }

    public Task<string> ImportSaveAsync(byte[] container)
    {
        return RunAsync(() =>
        {
            byte[] rom = _session?.Rom ?? throw new EmulatorHostException("Open the game the save belongs to first.");
            // The session is not saved first, as the import replaces it; the
            // card is, since it belongs to the library rather than the session.
            if (!SaveCard())
            {
                throw new EmulatorHostException("The inserted card could not be saved, so the save was not imported.");
            }
            Attach(OpenSession(rom, container));
            return WithCard($"Imported the save. {_session.StartStatus()}", ReconnectCard());
        });
    }

    public Task<string> ColdBootAsync()
    {
        return RunAsync(() =>
        {
            AndroidSession session = _session ?? throw new EmulatorHostException("No game is open.");
            session.Machine.Reset();
            RestartLinkPort();
            session.Controls.ConfigureHardware(session.Machine);
            session.Inputs.ResetHostModels();
            if (session.Controls.Selector is not null)
            {
                session.Inputs.SelectAccessory(0);
            }
            session.Inputs.Release();
            lock (_gate)
            {
                _inputs = 0;
            }
            _appliedInputs = 0;
            _framesSinceSave = 0;
            _stopped = false;
            // Discard sound queued before the restart, including when already paused.
            _audio?.Pause();
            _audio?.Flush();
            Present(session.Machine);
            return "Device restarted (cold boot). Flash progress kept.";
        });
    }

    public Task<string> SelectProfileAsync(string profile)
    {
        return RunAsync(() =>
        {
            AndroidSession session = _session ?? throw new EmulatorHostException("No game is open.");
            HandheldControls controls = Catalog().Resolve(session.Rom, profile);
            bool restart = controls.Id != session.Controls.Id;
            if (restart)
            {
                if (!SaveCard())
                {
                    throw new EmulatorHostException("The inserted card could not be saved, so the profile was not changed.");
                }
                session.SelectProfile(controls);
                RestartLinkPort();
                lock (_gate)
                {
                    _inputs = 0;
                }
                _appliedInputs = 0;
                _framesSinceSave = 0;
                _stopped = false;
                _audio?.Pause();
                _audio?.Flush();
                Present(session.Machine);
            }
            _profile = profile;
            return restart ? $"Device restarted with {controls.Name}. Flash progress kept."
                : $"Device profile: {(profile == "auto" ? "Automatic · " : "")}{controls.Name}.";
        });
    }

    public async Task ExportSaveAsync()
    {
        (byte[] container, string name) = await RunAsync(() =>
        {
            AndroidSession session = _session ?? throw new EmulatorHostException("No game is open.");
            // The card first, as for every save: the export must not resume against older card data.
            if (!SaveCard())
            {
                throw new EmulatorHostException("The inserted card could not be saved, so the save was not exported.");
            }
            return (session.Save(), session.Controls.Name);
        });
        string fileName = string.Concat(name.Select(
            character => Path.GetInvalidFileNameChars().Contains(character) ? '_' : character)) + ".sav";
        string path = Path.Combine(FileSystem.CacheDirectory, fileName);
        await File.WriteAllBytesAsync(path, container);
        await Share.Default.RequestAsync(new ShareFileRequest("Export save", new ShareFile(path)));
    }

    public void SetInput(int input, bool down)
    {
        if (input is < 0 or >= 32)
        {
            return;
        }
        lock (_gate)
        {
            _inputs = down ? _inputs | (1 << input) : _inputs & ~(1 << input);
        }
    }

    public void SetTouchRegion(int region)
    {
        Post(() =>
        {
            if (_session?.Controls.TouchScreen is not null && region is >= 0 and <= 4)
            {
                _session.Inputs.SetTouchRegion(region);
            }
        });
    }

    public void SelectAccessory(int index)
    {
        Post(() =>
        {
            if (_session?.Controls.Selector is { } selector && index >= 0 && index < selector.Choices.Length)
            {
                _session.Inputs.SelectAccessory(index);
            }
        });
    }

    public void SwipeBarcode(int number)
    {
        Post(() =>
        {
            if (_session?.Controls.BarcodeReader is { } reader && number >= 1 && number <= reader.CardCount)
            {
                _session.Inputs.TrySwipeBarcode(number);
            }
        });
    }

    public void TurnRotary(int steps, int transitionsPerSecond)
    {
        Post(() =>
        {
            if (_session?.Controls.Rotary is not null)
            {
                _session.Inputs.SetRotarySpeed(transitionsPerSecond);
                _session.Inputs.TurnRotary(steps);
            }
        });
    }

    public void SetPaused(bool paused)
    {
        SetMotionPaused(paused);
        Post(() => _paused = paused);
    }

    public void SetMuted(bool muted)
    {
        Post(() => _muted = muted);
    }

    public void Save()
    {
        Post(SaveSession);
    }

    public void SetCompiledCode(bool enabled)
    {
        Post(() =>
        {
            _compiledCode = enabled;
            if (_session is not null)
            {
                // Releases or starts compiling the running game's blocks.
                _session.Session.SetCompiler(ActiveCompiler);
            }
        });
    }

    public void SetScreenBounds(ScreenBounds bounds)
    {
        _surface.SetBounds(bounds);
    }

    /// <summary>The app left the screen: save, and stop until it returns.</summary>
    public void EnterBackground()
    {
        Post(() =>
        {
            _background = true;
            // Includes deep sleep, unlike Stopwatch's monotonic clock.
            _backgroundSince = Android.OS.SystemClock.ElapsedRealtime();
            SaveSession();
        });
    }

    /// <summary>The app is on screen again.</summary>
    public void LeaveBackground()
    {
        Post(() =>
        {
            if (!_background)
            {
                return;
            }
            _background = false;
            // The device kept time while the app was away, as on reopening a save.
            double away = (Android.OS.SystemClock.ElapsedRealtime() - _backgroundSince) / 1000.0 + _awayRemainder;
            ulong seconds = (ulong)away;
            _awayRemainder = away - seconds;
            if (_session is not null && seconds > 0)
            {
                _session.Session.AdvanceRtcSeconds(seconds);
            }
        });
    }

    private ILBlockCompiler? ActiveCompiler => _compiledCode ? _compiler : null;

    /// <summary>Opens a game, reporting a file that is not one (or a save that does not fit) to the interface.</summary>
    private AndroidSession OpenSession(byte[] rom, byte[]? importedSave, string? profile = null)
    {
        try
        {
            return AndroidSession.Open(_saveDirectory, rom, Catalog(), profile ?? _profile, importedSave);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException
            or UnauthorizedAccessException or NotSupportedException)
        {
            throw new EmulatorHostException(exception.Message, exception);
        }
    }

    private DeviceProfileCatalog Catalog()
    {
        return _catalog ?? throw new EmulatorHostException("The emulator has not started.");
    }

    [MemberNotNull(nameof(_session))]
    private void Attach(AndroidSession session)
    {
        if (_session is not null)
        {
            _session.Session.SetCompiler(null);
        }
        session.Session.SetCompiler(ActiveCompiler);
        _session = session;
        _stopped = false;
        _appliedInputs = 0;
        _framesSinceSave = 0;
        lock (_gate)
        {
            _inputs = 0;
        }
        Present(session.Machine);
    }

    private void SaveSession()
    {
        if (_session is null)
        {
            return;
        }
        if (!SaveCard())
        {
            return;
        }
        try
        {
            _session.Save();
            _framesSinceSave = 0;
            _events?.OnStatus($"Saved at {DateTime.Now:T} ({_session.LastSaveMilliseconds:F0} ms).");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _events?.OnStatus($"Saving failed: {exception.Message}");
        }
    }

    private void Post(Action command)
    {
        lock (_commands)
        {
            _commands.Enqueue(command);
        }
        _wake.Set();
    }

    private Task<T> RunAsync<T>(Func<T> command)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(() =>
        {
            try
            {
                completion.SetResult(command());
            }
            catch (Exception exception)
            {
                completion.SetException(exception);
            }
        });
        return completion.Task;
    }

    private void RunCommands()
    {
        while (true)
        {
            Action? command;
            lock (_commands)
            {
                if (!_commands.TryDequeue(out command))
                {
                    return;
                }
            }
            command();
        }
    }

    private void Run()
    {
        _audio = CreateAudio();
        var statistics = new FrameStatistics();
        double frameTicks = Stopwatch.Frequency / (double)FramesPerSecond;
        double deadline = Stopwatch.GetTimestamp();
        while (true)
        {
            RunCommands();
            if (_session is null || _paused || _stopped || _background)
            {
                if (_audio.PlayState == PlayState.Playing)
                {
                    _audio.Pause();
                }
                statistics.Restart();
                _wake.WaitOne(100);
                deadline = Stopwatch.GetTimestamp();
                continue;
            }
            if (_audio.PlayState != PlayState.Playing)
            {
                _audio.Play();
            }
            SyncLinkPort();
            ReportLinkStatistics();
            if (_linkPort is { AheadOfPeer: true } heldPort)
            {
                // Linked and ahead of the other device: hold this frame so both
                // run at the slower one's pace (see LinkPort.AheadOfPeer).
                heldPort.Poll();
                deadline += frameTicks;
                WaitForDeadline(ref deadline);
                continue;
            }
            long started = Stopwatch.GetTimestamp();
            try
            {
                ApplyInputs(_session.Inputs);
                _session.Machine.RunFrame();
                _linkPort?.Poll();
            }
            catch (Exception exception)
            {
                // An emulation fault stops the session; the interface shows the reason.
                _stopped = true;
                _events?.OnStopped(exception.Message);
                continue;
            }
            QueueAudio(_session.Machine, _audio);
            Present(_session.Machine);
            if (statistics.Record(started, Stopwatch.GetTimestamp()) is { } second)
            {
                _events?.OnStats(second);
            }
            if (++_framesSinceSave >= FramesPerSave)
            {
                SaveSession();
            }

            deadline += frameTicks;
            WaitForDeadline(ref deadline);
        }
    }

    private void WaitForDeadline(ref double deadline)
    {
        double wait = (deadline - Stopwatch.GetTimestamp()) * 1000 / Stopwatch.Frequency;
        if (wait >= 1)
        {
            _wake.WaitOne((int)wait);
        }
        else if (wait < -2000.0 / FramesPerSecond)
        {
            // Fell well behind (a long frame or a pause): start over rather than race to catch up.
            deadline = Stopwatch.GetTimestamp();
        }
    }

    private void ApplyInputs(DeviceInputs deviceInputs)
    {
        int inputs;
        lock (_gate)
        {
            inputs = _inputs;
        }
        int changed = inputs ^ _appliedInputs;
        for (int input = 0; changed != 0; input++, changed >>= 1)
        {
            if ((changed & 1) != 0)
            {
                deviceInputs.SetSlot(input, (inputs & (1 << input)) != 0);
            }
        }
        _appliedInputs = inputs;
    }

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
        int minimum = AudioTrack.GetMinBufferSize(Gpl951xx.SampleRate, ChannelOut.Stereo, AudioEncoding.Pcm16bit);
        return new AudioTrack.Builder()
            .SetAudioAttributes(new AudioAttributes.Builder()
                .SetUsage(AudioUsageKind.Game)!
                .SetContentType(AudioContentType.Music)!
                .Build()!)
            .SetAudioFormat(new AudioFormat.Builder()
                .SetEncoding(AudioEncoding.Pcm16bit)!
                .SetSampleRate(Gpl951xx.SampleRate)!
                .SetChannelMask(ChannelOut.Stereo)
                .Build()!)
            // Room for a few frames: a frame that runs late must not silence the sound.
            .SetBufferSizeInBytes(minimum * 4)
            .SetTransferMode(AudioTrackMode.Stream)
            .Build();
    }

    private static IEnumerable<(string Name, string Json)> LoadProfiles()
    {
        Assembly assembly = typeof(AndroidEmulatorHost).Assembly;
        foreach (string resource in assembly.GetManifestResourceNames())
        {
            if (!resource.StartsWith("profile:", StringComparison.Ordinal))
            {
                continue;
            }
            using System.IO.Stream stream = assembly.GetManifestResourceStream(resource)
                ?? throw new InvalidDataException($"Embedded profile '{resource}' is missing.");
            using var reader = new StreamReader(stream);
            yield return (resource["profile:".Length..], reader.ReadToEnd());
        }
    }
}
