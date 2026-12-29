// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

namespace GeneralPlus.Player;

/// <summary>
/// The device's rotating handle: a ring with a dot for every click, turned by dragging round it,
/// and a fixed indicator at the top that the dots click into.
/// </summary>
internal sealed class RotaryWheel : Control
{
    private const double Size = 140;
    // The picture is drawn on a square of this many units, as in the web interface.
    private const double Units = 120;
    private static readonly Point Middle = new(60, 62);
    private static readonly IBrush Band = Brush.Parse("#232D3F");
    private static readonly IBrush Dot = Brush.Parse("#BAD1FF");
    private static readonly IBrush ClickedIn = Brush.Parse("#47A7C3FF");
    private static readonly IPen Edge = new Pen(Brush.Parse("#4B607E"), 1.5);
    private static readonly IPen HeldEdge = new Pen(Brush.Parse("#A7C3FF"), 1.5);
    private static readonly IPen IndicatorEdge = new Pen(Brush.Parse("#A7C3FF"), 2, lineJoin: PenLineJoin.Round);
    private static readonly Geometry Indicator = Geometry.Parse("M46,3.5 H74 L60,27 Z");
    private readonly int _sectors;
    private readonly Action<int> _click;
    private readonly RotaryGear _gear = new();
    private readonly DispatcherTimer _repeat = new();
    private readonly TimeSpan _interval;
    private readonly bool[] _keys = new bool[2];
    private IPointer? _pointer;
    private double? _pointerAngle;
    private int _direction;
    private bool _animating;
    private long _lastFrame;

    /// <summary>
    /// A wheel of <paramref name="sectors"/> clicks a turn, calling <paramref name="click"/> with
    /// whole clicks, clockwise positive. Held keys show <paramref name="clicksPerSecond"/>.
    /// </summary>
    public RotaryWheel(int sectors, int clicksPerSecond, Action<int> click)
    {
        _sectors = sectors;
        _click = click;
        _interval = TimeSpan.FromSeconds(1.0 / clicksPerSecond);
        _repeat.Tick += (_, _) => ShowClick(_interval);
        Width = Size;
        Height = Size;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    /// <summary>
    /// Show a turning key or button, 0 left and 1 right, up or down. The device turns itself: one
    /// click for the press, then more at its own pace after twice as long.
    /// </summary>
    public void ShowKey(int side, bool down)
    {
        _keys[side] = down;
        int direction = (_keys[1] ? 1 : 0) - (_keys[0] ? 1 : 0);
        if (direction == _direction)
        {
            return;
        }
        _direction = direction;
        _repeat.Stop();
        if (direction != 0)
        {
            ShowClick(2 * _interval);
        }
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        // The whole square takes the pointer, not just what is drawn on it.
        context.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
        double scale = Bounds.Width / Units;
        using (context.PushTransform(Matrix.CreateScale(scale, scale)))
        {
            context.DrawEllipse(null, new Pen(Band, 15), Middle, 48, 48);
            IPen edge = _pointer is null ? Edge : HeldEdge;
            context.DrawEllipse(null, edge, Middle, 55.5, 55.5);
            context.DrawEllipse(null, edge, Middle, 40.5, 40.5);
            for (int dot = 0; dot < _sectors; dot++)
            {
                double angle = 2 * Math.PI * (dot + _gear.Shown) / _sectors;
                context.DrawEllipse(Dot, null, Middle + (new Point(Math.Sin(angle), -Math.Cos(angle)) * 48), 3.6, 3.6);
            }
            bool clicked = Math.Abs(_gear.Shown - _gear.Detent) < 0.1;
            context.DrawGeometry(clicked ? ClickedIn : null, IndicatorEdge, Indicator);
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_pointer is null && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            e.Handled = true;
            _pointer = e.Pointer;
            e.Pointer.Capture(this);
            _pointerAngle = AngleAt(e.GetPosition(this));
            _gear.Grab();
            Animate();
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (e.Pointer != _pointer)
        {
            return;
        }
        double? previous = _pointerAngle;
        _pointerAngle = AngleAt(e.GetPosition(this));
        if (_pointerAngle is { } to && previous is { } from)
        {
            double change = Math.IEEERemainder(to - from, 2 * Math.PI);
            Click(_gear.Turn(change * _sectors / (2 * Math.PI), Now()));
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.Pointer == _pointer)
        {
            LetGo();
            e.Pointer.Capture(null);
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (e.Pointer == _pointer)
        {
            LetGo();
        }
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _repeat.Stop();
        _animating = false;
        base.OnDetachedFromVisualTree(e);
    }

    private void LetGo()
    {
        _pointer = null;
        Click(_gear.Release());
        Animate();
    }

    private void Click(int detents)
    {
        if (detents != 0)
        {
            _click(detents);
        }
    }

    private void ShowClick(TimeSpan next)
    {
        _gear.Click(_direction);
        _repeat.Interval = next;
        _repeat.Start();
        Animate();
    }

    private void Animate()
    {
        InvalidateVisual();
        if (!_animating && TopLevel.GetTopLevel(this) is { } window)
        {
            _animating = true;
            _lastFrame = Stopwatch.GetTimestamp();
            window.RequestAnimationFrame(_ => NextFrame());
        }
    }

    private void NextFrame()
    {
        if (!_animating)
        {
            return;
        }
        double elapsed = Math.Min(50, Stopwatch.GetElapsedTime(_lastFrame).TotalMilliseconds);
        _lastFrame = Stopwatch.GetTimestamp();
        _animating = _gear.Advance(elapsed, Now());
        InvalidateVisual();
        if (_animating)
        {
            TopLevel.GetTopLevel(this)?.RequestAnimationFrame(_ => NextFrame());
        }
    }

    private static double Now()
    {
        return Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
    }

    // Near the middle the direction means nothing.
    private double? AngleAt(Point point)
    {
        double x = point.X - (Bounds.Width / 2);
        double y = point.Y - (Bounds.Height * Middle.Y / Units);
        return Math.Sqrt((x * x) + (y * y)) < Bounds.Width / 2 * 0.22 ? null : Math.Atan2(y, x);
    }
}
