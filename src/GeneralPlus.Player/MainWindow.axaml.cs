// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using GeneralPlus.Hosting;

namespace GeneralPlus.Player;

/// <summary>The emulator's window.</summary>
internal sealed partial class MainWindow : Window
{
    private readonly PlayerData? _data;
    private readonly PlayerHost? _host;
    private readonly string? _romToOpen;
    private WindowState _stateBeforeFullscreen;
    private bool _closeUnsaved;

    /// <summary>
    /// A window keeping its files in <paramref name="dataDirectory"/>. It starts on opening,
    /// with <paramref name="romToOpen"/> when given.
    /// </summary>
    public MainWindow(PlayerArguments arguments, Func<IAudioOutput?> openAudio, Func<IControllerSource?> openControllers)
    {
        _openControllers = openControllers;
        InitializeComponent();
        _romToOpen = arguments.Rom;
        string? problem = null;
        try
        {
            _data = PlayerData.Open(arguments.DataDirectory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            problem = $"GeneralPlus is already open, or {arguments.DataDirectory} cannot be written. {exception.Message}";
        }
        _host = new PlayerHost(Screen, arguments, openAudio) { Exporter = ExportAsync };
        Player = new PlayerViewModel(_host, _data);
        DataContext = Player;
        Player.PropertyChanged += (_, _) => ShowDevice();
        ToolbarContent.SizeChanged += (_, _) => FitToolbar();
        More.Flyout?.Closed += (_, _) => AccessoryMenu?.ShowChoices();
        Screen.Touched += Player.Client.SetTouchRegion;
        Buttons.CardsRequested += ChooseCard;
        if (problem is not null)
        {
            Player.Report(problem);
        }
        AddHandler(KeyDownEvent, OnGameKeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, OnGameKeyUp, RoutingStrategies.Tunnel);
        AddHandler(DragDrop.DropEvent, OnDrop);
        Deactivated += (_, _) => ReleaseKeys();
    }

    /// <summary>What the window shows.</summary>
    public PlayerViewModel Player { get; }

    /// <inheritdoc/>
    protected override async void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (_data is null)
        {
            return;
        }
        await Player.StartAsync();
        StartControllers(_openControllers);
        // Not beside the app, where one would look.
        if (_data.Directory == PlayerData.UserDirectory)
        {
            Player.Report($"Settings and saves are in {_data.Directory}.");
        }
        if (_romToOpen is not null)
        {
            await OpenRomFileAsync(_romToOpen);
        }
    }

    /// <inheritdoc/>
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        // The system ending the session leaves no time for a question.
        if (e.Cancel || _closeUnsaved || e.CloseReason == WindowCloseReason.OSShutdown || _host is null || _host.TrySave())
        {
            return;
        }
        e.Cancel = true;
        Player.AskUnsaved("Close without saving", discard =>
        {
            _closeUnsaved = discard;
            Close();
            return Task.CompletedTask;
        });
    }

    /// <inheritdoc/>
    protected override void OnClosed(EventArgs e)
    {
        Player.RememberVolume();
        StopControllers();
        // Saves the game and waits for it: the process may end right after.
        _host?.CloseLink();
        _host?.Shutdown();
        _data?.Dispose();
        base.OnClosed(e);
    }

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        // Also reached through the system: a macOS window's own fullscreen button.
        if (change.Property == WindowStateProperty && DataContext is PlayerViewModel player)
        {
            bool fullscreen = WindowState == WindowState.FullScreen;
            if (fullscreen != player.Fullscreen)
            {
                player.OnFullscreenChanged(fullscreen);
            }
        }
    }

    private void ShowDevice()
    {
        Buttons.Update(Player.Client, Player.Keys);
        if (CardChoice.Content is BarcodeCards cards)
        {
            cards.ReaderOn = Player.Client.CardReaderOn;
        }
        // After the bindings have taken the new name and buttons.
        Dispatcher.UIThread.Post(FitToolbar);
        Screen.AcceptsTouch = Player.Client.Controls?.TouchScreen is not null;
    }

    private void OnToggleFullscreen(object? sender, RoutedEventArgs e) => ToggleFullscreen();

    private void ToggleFullscreen()
    {
        if (WindowState == WindowState.FullScreen)
        {
            WindowState = _stateBeforeFullscreen;
            return;
        }
        _stateBeforeFullscreen = WindowState;
        WindowState = WindowState.FullScreen;
    }

    private void OnScreenPressed(object? sender, PointerPressedEventArgs e) => Player.HideToolbar();

    // The menu closes before its action, which may open a dialog in the window.
    private void OnMenuProfiles(object? sender, RoutedEventArgs e) => CloseMenuThen(Player.ShowProfiles);

    private void OnMenuHelp(object? sender, RoutedEventArgs e) => CloseMenuThen(ToggleHelp);

    private void OnHelp(object? sender, RoutedEventArgs e) => ToggleHelp();

    private void ToggleHelp()
    {
        if (Player.HelpOpen)
        {
            Player.CloseDialog();
            return;
        }
        Player.ShowHelp();
        HelpBody.Offset = default;
        // Page Up and Page Down scroll it.
        HelpBody.Focus();
    }

    private void OnMenuSave(object? sender, RoutedEventArgs e) => CloseMenuThen(Player.Save);

    private void OnMenuKeys(object? sender, RoutedEventArgs e) => CloseMenuThen(Player.ShowKeys);

    private void OnMenuBootRom(object? sender, RoutedEventArgs e) => CloseMenuThen(() => _ = ChooseBootRomAsync());

    private void OnMenuNoBootRom(object? sender, RoutedEventArgs e) => CloseMenuThen(() => _ = Player.RemoveBootRomAsync());

    private void OnMenuRestart(object? sender, RoutedEventArgs e) => CloseMenuThen(Player.ShowRestart);

    private void OnMenuExport(object? sender, RoutedEventArgs e) => CloseMenuThen(() => _ = Player.ExportSaveAsync());

    private void OnMenuRestorePrevious(object? sender, RoutedEventArgs e) => CloseMenuThen(() => _ = Player.RestorePreviousSaveAsync());

    private void OnMenuImport(object? sender, RoutedEventArgs e) => CloseMenuThen(() => _ = ImportSaveAsync());

    private void CloseMenuThen(Action action)
    {
        Options.Flyout?.Hide();
        action();
    }
}
