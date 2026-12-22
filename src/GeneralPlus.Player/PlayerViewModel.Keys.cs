// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia.Input;

namespace GeneralPlus.Player;

// Choosing which key does what.
internal sealed partial class PlayerViewModel
{
    private bool _keysOpen;
    private string? _choosingKeyFor;

    /// <summary>The player's keys.</summary>
    public KeyLayout Keys { get; private set; }

    /// <summary>Whether the keyboard dialog is open.</summary>
    public bool KeysOpen => _keysOpen;

    /// <summary>Whether the next key pressed is taken for a function.</summary>
    public bool ChoosingKey => _choosingKeyFor is not null;

    /// <summary>The functions and their keys.</summary>
    public IReadOnlyList<KeyChoice> KeyChoices { get; private set; } = [];

    /// <summary>Whether any key differs from the default.</summary>
    public bool KeysChanged => Keys.Changes.Count > 0;

    /// <summary>Opens the keyboard dialog.</summary>
    public void ShowKeys()
    {
        if (!DialogOpen)
        {
            _keysOpen = true;
            ListKeys();
            HoldGame();
        }
    }

    /// <summary>Waits for the key to use for a function; a second call for the same one stops waiting.</summary>
    public void ChooseKeyFor(string code)
    {
        _choosingKeyFor = _choosingKeyFor == code ? null : code;
        ListKeys();
        Refresh();
    }

    /// <summary>Takes a pressed key for the function waiting for one. Escape keeps the old key.</summary>
    public void TakeKey(PhysicalKey key)
    {
        if (_choosingKeyFor is not { } code)
        {
            return;
        }
        if (key == PhysicalKey.Escape)
        {
            ChooseKeyFor(code);
        }
        else if (KeyLayout.IsAllowed(key))
        {
            ApplyKeys(Keys.With(code, key));
        }
    }

    /// <summary>Gives every function its default key.</summary>
    public void RestoreKeys() => ApplyKeys(KeyLayout.Default);

    private void ApplyKeys(KeyLayout keys)
    {
        Keys = keys;
        _choosingKeyFor = null;
        ListKeys();
        Remember(_settings with { Keys = keys.Changes });
    }

    private void ListKeys()
    {
        KeyChoices = [.. KeyLayout.Choices.Select(choice => new KeyChoice(choice.Code, choice.Name,
            choice.Code == _choosingKeyFor ? "Press a key…" : Keys.NameFor(choice.Code)))];
    }
}
