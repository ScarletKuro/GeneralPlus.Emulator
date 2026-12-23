// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace GeneralPlus.Player;

/// <summary>
/// A button of the device, held for as long as the pointer is down on it. Each pointer
/// holds its own button, and the keyboard keeps playing: it never takes the focus.
/// </summary>
internal sealed class GameButton : Border
{
    private readonly Action<bool> _hold;
    private IPointer? _pointer;
    private bool _keyDown;

    /// <summary>A button calling <paramref name="hold"/> when pressed and released.</summary>
    public GameButton(Action<bool> hold)
    {
        _hold = hold;
        Classes.Add("game-button");
    }

    /// <summary>The key that does the same, as a browser key code.</summary>
    public string? KeyCode { get; init; }

    /// <summary>Called when the button goes down or up, by the pointer or its key.</summary>
    public Action<bool>? PressedChanged { get; set; }

    /// <summary>Show the button down while its key is.</summary>
    public void ShowKey(bool down)
    {
        _keyDown = down;
        ShowPressed();
    }

    /// <inheritdoc/>
    /// <summary>Lets go, as when the device is turned over under the finger.</summary>
    public void LetGo()
    {
        _keyDown = false;
        Release();
        ShowPressed();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_pointer is not null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }
        e.Handled = true;
        _pointer = e.Pointer;
        e.Pointer.Capture(this);
        ShowPressed();
        _hold(true);
    }

    /// <inheritdoc/>
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.Pointer == _pointer)
        {
            e.Handled = true;
            Release();
            e.Pointer.Capture(null);
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (e.Pointer == _pointer)
        {
            Release();
        }
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Release();
        base.OnDetachedFromVisualTree(e);
    }

    private void Release()
    {
        if (_pointer is not null)
        {
            _pointer = null;
            ShowPressed();
            _hold(false);
        }
    }

    private void ShowPressed()
    {
        bool down = _pointer is not null || _keyDown;
        if (down != Classes.Contains("down"))
        {
            Classes.Set("down", down);
            PressedChanged?.Invoke(down);
        }
    }
}
