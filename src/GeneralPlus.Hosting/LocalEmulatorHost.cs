// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Hosting;

/// <summary>
/// A host running the machine on its own thread in the app's process. An app
/// derives from it and supplies the picture, the sound, the device profiles
/// and what else its platform has: export, sensors, a link.
/// </summary>
/// <remarks>
/// Commands from the interface run on the emulation thread between frames,
/// so only that thread touches the machine. Input is latched under a lock
/// and applied at the start of each frame. Events are raised on the emulation
/// thread and must not wait for the interface.
/// </remarks>
public abstract partial class LocalEmulatorHost : IEmulatorHost
{
    private const int FramesPerSecond = 30;
    private readonly IVideoOutput _video;
    private readonly string _saveDirectory;
    private readonly string _cardDirectory;
    private readonly ImportedProfileFolder _importedProfiles;
    private readonly Lock _gate = new();
    private readonly Queue<Action> _commands = new();
    private readonly AutoResetEvent _wake = new(false);
    private volatile IEmulatorEvents? _events;
    // Replaced as a whole when the player imports or removes a profile.
    private volatile DeviceProfileCatalog? _catalog;
    private string? _profileProblem;
    private BlockCompiler? _compiler;
    private readonly InputLatch _inputs = new();

    // Emulation thread only.
    private LocalSession? _session;
    private bool _compiledCode;
    private bool _paused;
    private bool _muted;
    // Read when a new interface starts, on its thread.
    private volatile bool _cardReaderOn;
    private bool _stopped;
    private bool _background;
    private bool _closing;
    private long _backgroundSince;
    private double _awayRemainder;
    private Thread? _thread;
    private int _framesSinceSave;

    /// <summary>A host keeping saves and cards in folders under <paramref name="dataDirectory"/>.</summary>
    protected LocalEmulatorHost(IVideoOutput video, string dataDirectory)
    {
        _video = video;
        _saveDirectory = Path.Combine(dataDirectory, "saves");
        _cardDirectory = Path.Combine(dataDirectory, "cards");
        _importedProfiles = new ImportedProfileFolder(Path.Combine(dataDirectory, "imported-profiles"));
    }

    /// <summary>Frames between automatic saves: every 30 emulated seconds, as in the browser host.</summary>
    protected virtual int FramesPerSave => 900;

    /// <inheritdoc/>
    public virtual bool FillsScreen => false;

    /// <inheritdoc/>
    public virtual bool FiltersFilesByExtension => true;

    /// <inheritdoc/>
    public virtual bool PicksFiles => false;

    /// <inheritdoc/>
    public virtual Task<HostFile?> PickFileAsync() => Task.FromResult<HostFile?>(null);

    /// <summary>The open game's session; emulation thread only.</summary>
    protected LocalSession? Session => _session;

    /// <summary>The interface to report to, once it has started.</summary>
    protected IEmulatorEvents? Events => _events;

    /// <summary>Load the device profiles the app ships.</summary>
    protected abstract DeviceProfileCatalog LoadProfiles();

    /// <summary>Open the sound device, on the emulation thread; null plays without sound.</summary>
    protected abstract IAudioOutput? CreateAudio();

    /// <summary>A compiler for game code, or null where it is interpreted.</summary>
    protected virtual BlockCompiler? CreateCompiler() => null;

    /// <summary>Hand a file to the player, such as an exported save.</summary>
    /// <param name="title">What the player is doing, as a system dialog's title.</param>
    /// <param name="fileName">The name to suggest.</param>
    /// <param name="contents">The file's contents.</param>
    protected abstract Task ExportAsync(string title, string fileName, byte[] contents);

    /// <summary>A game to open at startup; taken once, by the first interface that starts.</summary>
    protected virtual HostLaunch? TakeLaunch() => null;

    /// <summary>Milliseconds since some start, counting time the system slept.</summary>
    protected virtual long ElapsedMilliseconds => Environment.TickCount64;

    /// <inheritdoc/>
    public Task<HostStart> StartAsync(IEmulatorEvents events, bool compiledCode)
    {
        _events = events;
        if (_thread is not null)
        {
            // The interface was created again (Android recreates its activity): the
            // emulation thread keeps running and reports to the new interface.
            SetCompiledCode(compiledCode);
            if (_screenSize is { } size)
            {
                events.OnScreenSize(size.Item1, size.Item2);
            }
            events.OnCardReader(_cardReaderOn);
            return Task.FromResult(new HostStart(Catalog(), _compiler is not null, TakeLaunch(), _profileProblem));
        }
        try
        {
            Directory.CreateDirectory(_saveDirectory);
            _catalog = _importedProfiles.AddTo(LoadProfiles(), out _profileProblem);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            throw new EmulatorHostException($"Device profiles could not be loaded: {exception.Message}", exception);
        }
        _compiler = CreateCompiler();
        _compiledCode = compiledCode;
        _thread = new Thread(Run, 16 * 1024 * 1024)
        {
            IsBackground = true,
            Name = "Emulation",
            Priority = ThreadPriority.AboveNormal,
        };
        _thread.Start();
        return Task.FromResult(new HostStart(_catalog, _compiler is not null, TakeLaunch(), _profileProblem));
    }

    /// <summary>
    /// The reference BIOS that games opened from now on start from, where they can;
    /// null starts them independently.
    /// </summary>
    public byte[]? BootRom { get; set; }

    /// <inheritdoc/>
    public bool HasBootRom => BootRom is not null;

    /// <inheritdoc/>
    public Task<string?> OpenGameAsync(string name, RomImage rom, string profile, bool discardUnsaved = false)
    {
        byte[]? bootRom = BootRom;
        return RunAsync<string?>(() =>
        {
            if (!SaveSession() && !discardUnsaved)
            {
                return null;
            }
            Attach(OpenSession(name, rom, bootRom, profile));
            return WithCard(_session.StartStatus(), ReconnectCard());
        });
    }

    /// <inheritdoc/>
    public Task<string> ColdBootAsync()
    {
        return RunAsync(() =>
        {
            LocalSession session = _session ?? throw new EmulatorHostException("No game is open.");
            session.ColdBoot();
            _link.Restart();
            lock (_gate)
            {
                _inputs.Clear();
            }
            RestartAutosave();
            _stopped = false;
            DiscardAudio();
            Present(session.Machine);
            return "Device restarted (cold boot). Flash progress kept.";
        });
    }

    /// <inheritdoc/>
    public Task<string> SelectProfileAsync(string profile)
    {
        return RunAsync(() =>
        {
            LocalSession session = _session ?? throw new EmulatorHostException("No game is open.");
            HandheldControls controls = Catalog().Resolve(session.Rom, profile, session.BootRom is not null);
            // An imported profile may have been updated under its ID.
            bool restart = controls != session.Controls;
            if (restart)
            {
                if (!SaveCard())
                {
                    throw new EmulatorHostException("The inserted card could not be saved, so the profile was not changed.");
                }
                session.SelectProfile(controls);
                _link.Restart();
                lock (_gate)
                {
                    _inputs.Clear();
                }
                RestartAutosave();
                _stopped = false;
                DiscardAudio();
                Present(session.Machine);
            }
            return restart ? $"Device restarted with {controls.Name}. Flash progress kept."
                : $"Device profile: {(profile == "auto" ? "Automatic · " : "")}{controls.Name}.";
        });
    }

    /// <inheritdoc/>
    public void SetInput(int input, bool down)
    {
        if (input is < 0 or >= 32)
        {
            return;
        }
        lock (_gate)
        {
            _inputs.Set(input, down, Stopwatch.GetTimestamp());
        }
    }

    /// <inheritdoc/>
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

    /// <inheritdoc/>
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

    /// <inheritdoc/>
    public virtual void SendInput(InputCommand command)
    {
        Post(() => _session?.Inputs.TryApply(command));
    }

    /// <inheritdoc/>
    public void TurnHandle(int detents)
    {
        Post(() =>
        {
            if (_session?.Controls.Rotary is not null)
            {
                _session.Inputs.TurnHandle(detents);
            }
        });
    }

    /// <inheritdoc/>
    public virtual void SetPaused(bool paused)
    {
        Post(() => _paused = paused);
    }

    /// <inheritdoc/>
    public void SetMuted(bool muted)
    {
        Post(() =>
        {
            _muted = muted;
            if (muted)
            {
                _volume.Rest();
            }
        });
    }

    /// <inheritdoc/>
    public void SetVolume(float gain)
    {
        Post(() =>
        {
            if (_volume.Gain == gain)
            {
                return;
            }
            _volume.Gain = gain;
            if (Resting)
            {
                // What was queued before the pause has the old volume.
                DiscardAudio();
            }
        });
    }

    /// <inheritdoc/>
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

    /// <inheritdoc/>
    public virtual void SetScreenBounds(ScreenBounds bounds)
    {
    }

    /// <inheritdoc/>
    public virtual Task<DeviceMotionStatus> SetDeviceMotionAsync(DeviceMotionUse use, bool requestPermission = false)
    {
        return Task.FromResult(DeviceMotionStatus.Unavailable);
    }

    /// <summary>
    /// Save the open game and wait for it; false when that failed, for the reason the status gives.
    /// Asked before closing, while the player can still decide.
    /// </summary>
    public bool TrySave()
    {
        return _thread is null || RunAsync(SaveSession).GetAwaiter().GetResult();
    }

    /// <summary>Save the open game if possible and end the emulation thread, before the app closes.</summary>
    public void Shutdown()
    {
        if (_thread is not { } thread)
        {
            return;
        }
        Post(() =>
        {
            SaveSession();
            _closing = true;
        });
        thread.Join();
    }

    /// <summary>The app left the screen: save, and stop until it returns.</summary>
    public void EnterBackground()
    {
        Post(() =>
        {
            _background = true;
            _backgroundSince = ElapsedMilliseconds;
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
            double away = ((ElapsedMilliseconds - _backgroundSince) / 1000.0) + _awayRemainder;
            ulong seconds = (ulong)away;
            _awayRemainder = away - seconds;
            if (_session is not null && seconds > 0)
            {
                _session.Session.AdvanceRtcSeconds(seconds);
            }
        });
    }

    private BlockCompiler? ActiveCompiler => _compiledCode ? _compiler : null;

    /// <summary>Opens a game, reporting a file that is not one (or a save that does not fit) to the interface.</summary>
    private LocalSession OpenSession(string name, RomImage rom, byte[]? bootRom, string profile, byte[]? importedSave = null, LocalSession? replaced = null)
    {
        try
        {
            return LocalSession.Open(_saveDirectory, name, rom, Catalog(), profile, importedSave, bootRom, replaced);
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
    private void Attach(LocalSession session)
    {
        if (_session is not null)
        {
            _session.Session.SetCompiler(null);
        }
        session.Session.SetCompiler(ActiveCompiler);
        _session = session;
        _stopped = false;
        RestartAutosave();
        lock (_gate)
        {
            _inputs.Clear();
        }
        Present(session.Machine);
    }
}
