// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia.Controls;
using Avalonia.Input;
using GeneralPlus.Hosting;

namespace GeneralPlus.Player;

// The keyboard. Keys are known by where they are, so that the layout does not matter.
internal sealed partial class MainWindow
{
    private readonly HashSet<string> _heldKeys = [];

    private void OnGameKeyDown(object? sender, KeyEventArgs e)
    {
        if (Player.DialogOpen)
        {
            ReleaseKeys();
            if (e.Key == Key.Escape)
            {
                Player.CloseDialog();
                e.Handled = true;
            }
            return;
        }
        if (e.Key == Key.F11 || e.Key == Key.Escape && WindowState == WindowState.FullScreen)
        {
            ToggleFullscreen();
            e.Handled = true;
            return;
        }
        if (e.KeyModifiers is KeyModifiers.Control or KeyModifiers.Meta)
        {
            if (e.Key == Key.O && Player.Ready)
            {
                _ = OpenRomAsync();
                e.Handled = true;
            }
            return;
        }
        if (GameKey(e.PhysicalKey) is not { } code || !Player.Playing)
        {
            return;
        }
        // Even with a button focused, a game key plays the game; Enter presses the button.
        e.Handled = true;
        Buttons.ShowKey(code, down: true);
        Player.Client.OnKey(code, down: true, repeat: !_heldKeys.Add(code));
    }

    private void OnGameKeyUp(object? sender, KeyEventArgs e)
    {
        if (GameKey(e.PhysicalKey) is { } code && _heldKeys.Remove(code))
        {
            e.Handled = true;
            Buttons.ShowKey(code, down: false);
            Player.Client.OnKey(code, down: false, repeat: false);
        }
    }

    // The window no longer sees the keys come up.
    private void ReleaseKeys()
    {
        foreach (string code in _heldKeys)
        {
            Buttons.ShowKey(code, down: false);
            Player.Client.OnKey(code, down: false, repeat: false);
        }
        _heldKeys.Clear();
    }

    /// <summary>The key's name in the shared map, which uses the browser's names; null for a key it cannot hold.</summary>
    private string? GameKey(PhysicalKey key)
    {
        string? code = key switch
        {
            >= PhysicalKey.A and <= PhysicalKey.Z => $"Key{key}",
            >= PhysicalKey.Digit0 and <= PhysicalKey.Digit9 => key.ToString(),
            PhysicalKey.ArrowLeft or PhysicalKey.ArrowRight or PhysicalKey.ArrowUp or PhysicalKey.ArrowDown
                or PhysicalKey.Space => key.ToString(),
            _ => null
        };
        if (code is null or "Space" or "KeyM")
        {
            return code;
        }
        return Player.Client.Controls is { } controls && KeyboardMap.IsGameKey(code, controls) ? code : null;
    }
}
