// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace GeneralPlus.Player;

/// <summary>A three-notch handle. Press anywhere on the track or drag across stops.</summary>
internal sealed class TrainLever : Border
{
    private const int StopHeight = 32;
    private readonly Action<int> _move;
    private readonly Border _grip;
    private readonly TextBlock[] _labels = new TextBlock[3];
    private IPointer? _pointer;
    private int _notch;

    public TrainLever(bool brake, KeyLayout keys, Action<int> move)
    {
        _move = move;
        string name = brake ? "Brake" : "Power";
        string pair = brake ? keys.NamesFor("KeyW", "KeyS") : keys.NamesFor("ArrowUp", "ArrowDown");
        string[] labels = brake ? ["Off", "Light", "Full"] : ["Off", "Slow", "Fast"];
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
            Background = Brush.Parse(brake ? "#FF977F" : "#83CAFF"),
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
            Children = { new TextBlock { Classes = { "key" }, Text = $"{name}  {pair}" }, track }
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
