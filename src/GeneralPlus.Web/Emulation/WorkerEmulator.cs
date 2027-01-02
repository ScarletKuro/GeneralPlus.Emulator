// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using GeneralPlus.Core.Storage;
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Peripherals.Sound;
using GeneralPlus.Core.Peripherals.Video;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Hosting;
using GeneralPlus.Web.Interop;

namespace GeneralPlus.Web.Emulation;

/// <summary>
/// Runs the open session in the emulation worker, from the worker's
/// animation frames: paces emulated frames, applies input, draws to the
/// worker's canvas, sends audio to the page's audio worklet and saves
/// periodically.
/// </summary>
/// <remarks>
/// The page's main thread only shows the interface, so a heavy frame delays
/// neither its input events nor its rendering.
/// </remarks>
internal sealed partial class WorkerEmulator
{
    // As the desktop: save every 30 emulated seconds.
    private const int FramesPerSave = 900;
    private readonly DeviceProfileCatalog _installedProfiles;
    // With those the player imported.
    private DeviceProfileCatalog _catalog;
    private readonly BlockCompiler? _compiler;
    private bool _compiledCode;
    private readonly FramePacer _pacer = new();
    private readonly InputLatch _inputs = new();
    private BrowserSession? _session;
    // The open game's ROM file, to reopen it with an imported save.
    private RomImage? _rom;
    private bool _paused;
    private bool _muted;
    private bool _turnedOver;
    private bool _cardReaderOn;
    private bool _stopped;
    private bool _changingSession;
    // Saves, card operations and session changes each capture and commit in
    // turn, so an older checkpoint never lands after a newer one.
    private readonly SemaphoreSlim _saveGate = new(1);
    private uint[] _rgba = [];
    private short[] _audio = [];
    private int _framesSinceSave;
    private double _speedStarted = double.NaN;
    private int _speedFrames;
    private double _frameTimeTotal;
    private double _frameTimeWorst;
    // When the last frame started; NaN after a pause or a new game.
    private double _lastFrameAt = double.NaN;
    private double _gapWorst;
    private int _collectionsAtStart;
    private long _allocatedAtStart;

    /// <param name="catalog">Device profiles to resolve games against.</param>
    /// <param name="compiler">Runs guest code as generated code when not null.</param>
    /// <param name="compiledCode">Whether to use <paramref name="compiler"/>, as the player chose.</param>
    public WorkerEmulator(DeviceProfileCatalog catalog, BlockCompiler? compiler, bool compiledCode)
    {
        _installedProfiles = catalog;
        _catalog = catalog;
        _compiler = compiler;
        _compiledCode = compiledCode;
    }

    /// <summary>The compiler machines use now: null when there is none or the player turned compiled code off.</summary>
    private BlockCompiler? ActiveCompiler => _compiledCode ? _compiler : null;

    /// <summary>
    /// Turn compiled code on or off, for the running game too. Emulation is
    /// the same either way; only speed changes.
    /// </summary>
    public void SetCompiledCode(bool enabled)
    {
        if (enabled == _compiledCode)
        {
            return;
        }
        _compiledCode = enabled;
        if (_session is not null)
        {
            // Releases or starts compiling the running game's blocks.
            _session.Session.SetCompiler(ActiveCompiler);
        }
    }

    /// <summary>
    /// Use these imported profiles beside the installed ones from now on; the running game keeps its
    /// board. The page has checked them.
    /// </summary>
    public void UseImportedProfiles(IEnumerable<(string Name, string Json)> profiles)
    {
        _catalog = _installedProfiles.WithStoredImports(profiles, out _);
    }

    /// <summary>
    /// Open a game, saving the previous one first; returns the status line. Null when saving failed:
    /// the previous game then stays open, unless <paramref name="discardUnsaved"/> gives it up.
    /// </summary>
    public async Task<string?> OpenAsync(RomImage rom, string profile, bool discardUnsaved)
    {
        HandheldControls controls = _catalog.Resolve(rom, profile);
        await BeginSessionChangeAsync();
        try
        {
            bool saved = _session is null || await SaveCoreAsync() is not null;
            if (!saved && !discardUnsaved)
            {
                return null;
            }
            // The previous game runs on if this one cannot be opened.
            BrowserSession session = await BrowserSession.OpenAsync(rom, controls);
            string? card = await _cards.ReconnectAsync(session.Machine);
            Start(session, rom);
            return WithCard(session.StartStatus(), card);
        }
        finally
        {
            EndSessionChange();
        }
    }

    /// <summary>
    /// Wait for the save gate and hold the machine: what it wrote to its card or flash after the save
    /// that ends the session would be lost.
    /// </summary>
    private async Task BeginSessionChangeAsync()
    {
        await EnterSaveGateAsync();
        _changingSession = true;
    }

    private void EndSessionChange()
    {
        _changingSession = false;
        RestartTiming();
        _saveGate.Release();
    }

    /// <summary>
    /// Replace the open game's save with a save container, such as one
    /// exported from another browser or written by another frontend, and continue
    /// from it. A container for another game is refused and the game runs on.
    /// </summary>
    public async Task<string> ImportSaveAsync(byte[] container)
    {
        await BeginSessionChangeAsync();
        try
        {
            return await ImportAsync(container, "Imported the save");
        }
        finally
        {
            EndSessionChange();
        }
    }

    /// <summary>Whether an import replaced a save of the open game, which is kept.</summary>
    public async Task<bool> HasPreviousSaveAsync()
    {
        return _session is { } session && await session.LoadPreviousSaveAsync() is not null;
    }

    /// <summary>Continue from the save the last import replaced; the running session takes its place.</summary>
    public async Task<string> RestorePreviousSaveAsync()
    {
        await BeginSessionChangeAsync();
        try
        {
            BrowserSession session = _session ?? throw new InvalidOperationException("No game is open.");
            byte[] previous = await session.LoadPreviousSaveAsync()
                ?? throw new InvalidOperationException("There is no previous save.");
            return await ImportAsync(previous, "Restored the previous save");
        }
        finally
        {
            EndSessionChange();
        }
    }

    // The caller changes the session.
    private async Task<string> ImportAsync(byte[] container, string done)
    {
        if (_session is not { } replaced || _rom is null)
        {
            throw new InvalidOperationException("Open the game the save belongs to first.");
        }
        // The card belongs to the library rather than the session, so it is saved for itself.
        await _cards.SaveAsync(replaced.Machine);
        // Ready to run, with its card, before anything stored is replaced.
        BrowserSession session = replaced.Import(_rom, replaced.Controls, container);
        CardLibrary cards = CreateCardLibrary();
        string? card = await cards.ReconnectAsync(session.Machine);
        await session.StoreImportedAsync(container, replaced);
        _cards = cards;
        Start(session, _rom);
        return WithCard(ImportStatus.Describe(done, session.Resumed, session.StartStatus()), card);
    }

    public async Task<string> SelectProfileAsync(string profile)
    {
        await BeginSessionChangeAsync();
        try
        {
            BrowserSession session = _session ?? throw new InvalidOperationException("No game is open.");
            HandheldControls controls = _catalog.Resolve(_rom!, profile);
            // An imported profile may have been updated under its ID.
            bool restart = controls != session.Controls;
            if (restart)
            {
                // Store card writes before the new profile can disconnect its slot.
                await _cards.SaveAsync(session.Machine);
                _link.Restart();
                session.SelectProfile(controls);
                RunFromStart(session);
            }
            return restart ? $"Device restarted with {controls.Name}. Flash progress kept."
                : $"Device profile: {(profile == "auto" ? "Automatic · " : "")}{controls.Name}.";
        }
        finally
        {
            EndSessionChange();
        }
    }

    /// <summary>Restart in place, serialized with saves and card operations.</summary>
    public async Task<string> ColdBootAsync()
    {
        await EnterSaveGateAsync();
        try
        {
            BrowserSession session = _session ?? throw new InvalidOperationException("No game is open.");
            _link.Restart();
            session.ColdBoot();
            RunFromStart(session);
            return "Device restarted (cold boot). Flash progress kept.";
        }
        finally
        {
            _saveGate.Release();
        }
    }

    /// <summary>
    /// Save, and send the save container to the page as a file to download. When the browser does not
    /// store it, the file is the only way to keep the progress.
    /// </summary>
    public async Task ExportSaveAsync()
    {
        await EnterSaveGateAsync();
        try
        {
            BrowserSession session = _session ?? throw new InvalidOperationException("No game is open.");
            CardSnapshot? card = _cards.Capture(session.Machine);
            byte[] container = session.Capture();
            bool cardStored = false;
            try
            {
                await StoreCardAsync(card);
                cardStored = true;
                await StoreSessionAsync(session, container);
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or JSException)
            {
                WorkerBridge.PostStatus(ExportStatus.Describe(exception.Message, cardLost: !cardStored));
            }
            string name = string.Concat(session.Controls.Name.Select(
                character => Path.GetInvalidFileNameChars().Contains(character) ? '_' : character));
            WorkerBridge.PostSaveFile(container, name + ".sav");
        }
        finally
        {
            _saveGate.Release();
        }
    }

    /// <summary>Releases the generated code of the running game's machine, which is being replaced.</summary>
    private void RetireSession()
    {
        if (_session is not null)
        {
            _session.Session.SetCompiler(null);
            _session = null;
        }
    }

    private void Start(BrowserSession session, RomImage rom)
    {
        RetireSession();
        session.Session.SetCompiler(ActiveCompiler);
        _session = session;
        _rom = rom;
        RunFromStart(session);
    }

    // Nothing held, counted or timed before goes on into the session.
    private void RunFromStart(BrowserSession session)
    {
        _stopped = false;
        _inputs.Clear();
        _framesSinceSave = 0;
        RestartTiming();
        Present(session.Machine);
    }

    private void RestartTiming()
    {
        _pacer.Reset();
        _speedStarted = double.NaN;
        _lastFrameAt = double.NaN;
    }

    private static string WithCard(string status, string? card)
    {
        return card is null ? status : $"{status} {card}";
    }

    public void SetPaused(bool paused)
    {
        _paused = paused;
        RestartTiming();
    }

    public void SetMuted(bool muted)
    {
        _muted = muted;
    }

    /// <summary>Press or release an input (a HandheldControls index); it applies during the next frame.</summary>
    /// <param name="input">The input's index.</param>
    /// <param name="down">True for a press.</param>
    /// <param name="age">Milliseconds since it happened: a running frame delays the page's messages.</param>
    public void SetInput(int input, bool down, double age)
    {
        if (input is >= 0 and < 32)
        {
            long delay = (long)(Math.Max(age, 0) * Stopwatch.Frequency / 1000);
            _inputs.Set(input, down, Stopwatch.GetTimestamp() - delay);
        }
    }

    public void SetTouchRegion(int region)
    {
        if (_session?.Controls.TouchScreen is not null && region is >= 0 and <= 4)
        {
            _session.Inputs.SetTouchRegion(region);
        }
    }

    public void SetMotionActivity(int activity)
    {
        if (_session?.Controls.MotionContact is not null && activity is >= 0 and <= 1000)
        {
            _session.Inputs.SetMotionActivity(activity);
        }
    }

    public void SelectAccessory(int index)
    {
        if (_session?.Controls.Selector is { } selector && index >= 0 && index < selector.Choices.Length)
        {
            _session.Inputs.SelectAccessory(index);
        }
    }

    public void SendInput(InputCommand command)
    {
        _session?.Inputs.TryApply(command);
        ReportTurnedOver();
    }

    /// <summary>Moves the device as the player's phone moves.</summary>
    public void FollowPhone(PhoneMotion reading)
    {
        if (_session?.Controls.Motion is not null)
        {
            _session.Inputs.FollowPhone(reading);
            ReportTurnedOver();
        }
    }

    private void ReportTurnedOver()
    {
        bool turnedOver = _session?.Inputs.TurnedOver ?? false;
        if (turnedOver != _turnedOver)
        {
            _turnedOver = turnedOver;
            WorkerBridge.PostTurnedOver(turnedOver);
        }
    }

    private void ReportCardReader()
    {
        bool on = _session?.Inputs.CardReaderOn ?? false;
        if (on != _cardReaderOn)
        {
            _cardReaderOn = on;
            WorkerBridge.PostCardReader(on);
        }
    }

    public void TurnHandle(int detents)
    {
        if (_session?.Controls.Rotary is not null)
        {
            _session.Inputs.TurnHandle(detents);
        }
    }

    /// <summary>Save the open game to IndexedDB; returns the container, or null without a game or when saving failed.</summary>
    public async Task<byte[]?> SaveAsync()
    {
        await EnterSaveGateAsync();
        try
        {
            return await SaveCoreAsync();
        }
        finally
        {
            _saveGate.Release();
        }
    }

    // The caller holds the save gate.
    private async Task<byte[]?> SaveCoreAsync()
    {
        BrowserSession? session = _session;
        if (session is null)
        {
            return null;
        }
        try
        {
            // Card and checkpoint at the same machine boundary; the card is
            // stored first, so a failure leaves the previous save in place.
            CardSnapshot? card = _cards.Capture(session.Machine);
            byte[] container = session.Capture();
            await StoreCardAsync(card);
            await StoreSessionAsync(session, container);
            return container;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or JSException)
        {
            WorkerBridge.PostStatus($"Saving failed: {exception.Message}");
            return null;
        }
    }

    private Task StoreCardAsync(CardSnapshot? card)
    {
        return card is null ? Task.CompletedTask : _cards.StoreAsync(card);
    }

    private async Task StoreSessionAsync(BrowserSession session, byte[] container)
    {
        await session.StoreAsync(container);
        _framesSinceSave = 0;
        ReportSaved(session);
    }

    public void OnAnimationFrame(double now)
    {
        if (_session is null || _changingSession)
        {
            return;
        }
        if (_paused || _stopped)
        {
            AdvanceAutosave();
            return;
        }
        if (!_pacer.FrameDue(now))
        {
            return;
        }
        try
        {
            if (!double.IsNaN(_lastFrameAt))
            {
                _gapWorst = Math.Max(_gapWorst, now - _lastFrameAt);
            }
            _lastFrameAt = now;
            if (WaitForLink(_session))
            {
                return;
            }
            long started = Stopwatch.GetTimestamp();
            ApplyInputs(_session.Inputs);
            _session.Machine.RunFrame();
            _session.Inputs.FinishFrame();
            _link.Port?.Poll();
            QueueAudio(_session.Machine);
            Present(_session.Machine);
            RecordFrameTime(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
        catch (Exception exception)
        {
            // An emulation fault stops the session; the page shows the reason.
            _stopped = true;
            WorkerBridge.PostStopped(exception.Message);
            return;
        }
        _framesSinceSave++;
        if (_autosave is not null)
        {
            AdvanceAutosave();
        }
        else if (_framesSinceSave >= FramesPerSave && _saveGate.CurrentCount != 0)
        {
            BeginAutosave(_session);
        }
        MeasureSpeed(now);
    }

    /// <summary>Pass on the buttons that changed since the last frame.</summary>
    private void ApplyInputs(DeviceInputs inputs)
    {
        foreach (InputChange change in _inputs.TakeFrame(Stopwatch.GetTimestamp()))
        {
            inputs.ScheduleSlot(change.Input, change.Down, change.Position);
        }
    }

    private void RecordFrameTime(double milliseconds)
    {
        _frameTimeTotal += milliseconds;
        _frameTimeWorst = Math.Max(_frameTimeWorst, milliseconds);
    }

    /// <summary>Send the frame rate, frame times and collections to the page once a second.</summary>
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
            double seconds = elapsed / 1000;
            WorkerBridge.PostStats(
                _speedFrames / seconds,
                _frameTimeTotal / _speedFrames,
                _frameTimeWorst,
                _gapWorst,
                GC.CollectionCount(0) - _collectionsAtStart,
                (GC.GetAllocatedBytesForCurrentThread() - _allocatedAtStart) / 1024.0 / seconds);
            StartMeasurement(now);
        }
    }

    private void StartMeasurement(double now)
    {
        _speedStarted = now;
        _speedFrames = 0;
        _frameTimeTotal = 0;
        _frameTimeWorst = 0;
        _gapWorst = 0;
        _collectionsAtStart = GC.CollectionCount(0);
        _allocatedAtStart = GC.GetAllocatedBytesForCurrentThread();
    }

    /// <summary>Send the frame's audio as one channel, which the browser plays in both ears.</summary>
    private void QueueAudio(IMachine machine)
    {
        ReadOnlySpan<short> stereo = CollectionsMarshal.AsSpan(machine.Audio);
        int frames = stereo.Length / 2;
        if (_muted || frames == 0)
        {
            return;
        }
        if (_audio.Length < frames)
        {
            _audio = new short[frames];
        }
        Span<short> mono = _audio.AsSpan(0, frames);
        AudioOutput.MixMono(stereo, mono);
        WorkerBridge.QueueAudio(MemoryMarshal.AsBytes(mono));
    }

    /// <summary>Convert the machine's ARGB pixels to the canvas's RGBA bytes and draw them.</summary>
    private void Present(IMachine machine)
    {
        ReportCardReader();
        int count = machine.PixelWidth * machine.PixelHeight;
        if (_rgba.Length != count)
        {
            _rgba = new uint[count];
        }
        VideoOutput.ToRgba(machine.Pixels.AsSpan(0, count), _rgba);
        WorkerBridge.DrawFrame(MemoryMarshal.AsBytes(_rgba.AsSpan()), machine.PixelWidth, machine.PixelHeight);
    }
}
