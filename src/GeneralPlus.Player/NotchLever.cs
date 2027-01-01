// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace GeneralPlus.Player;

/// <summary>A three-notch handle. Press anywhere on the track or drag across stops.</summary>
internal sealed class NotchLever : Border
{
    private const int StopHeight = 32;
    private readonly Action<int> _move;
    private readonly Border _grip;
    private readonly TextBlock[] _labels = new TextBlock[3];
    private IPointer? _pointer;
    private int _notch;

    /// <param name="name">What the handle is called.</param>
    /// <param name="keys">The names of the keys that move it.</param>
    /// <param name="labels">What stands beside the three notches, from the top.</param>
    /// <param name="grip">The handle's colour.</param>
    /// <param name="move">Receives the notch it is moved to, from 0 at the top.</param>
    public NotchLever(string name, string keys, string[] labels, Color grip, Action<int> move)
    {
        _move = move;
        AutomationProperties.SetName(this, name);
        Background = Brush.Parse("#192434");
        CornerRadius = new CornerRadius(14);
        Padding = new Thickness(6);
        Width = 120;
        var track = new Grid { RowDefinitions = new RowDefinitions("32,32,32"), Height = StopHeight * 3 };
        var slot = new Border
        {
            Background = Brush.Parse("#0B111B"),
            Width = 8,
            Margin = new Thickness(22, 10, 0, 10),
            HorizontalAlignment = HorizontalAlignment.Left,
            CornerRadius = new CornerRadius(4)
        };
        Grid.SetRowSpan(slot, 3);
        track.Children.Add(slot);
        _grip = new Border
        {
            Background = new SolidColorBrush(grip),
            Width = 48,
            Height = 24,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(2, 0, 0, 0),
            CornerRadius = new CornerRadius(6)
        };
        track.Children.Add(_grip);
        for (int i = 0; i < labels.Length; i++)
        {
            var label = new TextBlock
            {
                Text = labels[i],
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 0, 6, 0)
            };
            _labels[i] = label;
            Grid.SetRow(label, i);
            track.Children.Add(label);
        }
        Child = new StackPanel
        {
            Children = { new TextBlock { Classes = { "key" }, Text = $"{name}  {keys}" }, track }
        };
        track.Background = Brushes.Transparent;
        track.PointerPressed += (_, e) =>
        {
            if (_pointer is null && e.GetCurrentPoint(track).Properties.IsLeftButtonPressed)
            {
                _pointer = e.Pointer;
                e.Pointer.Capture(track);
                Move(e.GetPosition(track).Y);
                e.Handled = true;
            }
        };
        track.PointerMoved += (_, e) =>
        {
            if (_pointer == e.Pointer)
            {
                Move(e.GetPosition(track).Y);
            }
        };
        track.PointerReleased += (_, e) =>
        {
            if (_pointer == e.Pointer)
            {
                Move(e.GetPosition(track).Y);
                e.Pointer.Capture(null);
            }
        };
        track.PointerCaptureLost += (_, _) => _pointer = null;
        Show(0);
    }

    private void Move(double y)
    {
        int notch = Math.Clamp((int)(y / StopHeight), 0, 2);
        if (notch != _notch)
        {
            Show(notch);
            _move(notch);
        }
    }

    public void Show(int notch)
    {
        _notch = notch;
        Grid.SetRow(_grip, notch);
        for (int i = 0; i < _labels.Length; i++)
        {
            _labels[i].Foreground = i == notch ? _grip.Background : Brushes.LightGray;
        }
    }
}
