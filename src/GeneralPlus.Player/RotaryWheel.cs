// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace GeneralPlus.Player;

/// <summary>A handle dragged round, which turns the device's encoder as far and as fast.</summary>
internal sealed class RotaryWheel : Control
{
    // Speed counts only time spent turning: a longer gap between two movements was spent
    // holding still. The longest step bounds how far a resumed turn can lag behind.
    private const double LongestGap = 50;
    private const double LongestStep = 250;
    private const int FastestSpeed = 48000;
    private readonly int _transitionsPerTurn;
    private readonly Action<int, int> _turn;
    private IPointer? _pointer;
    private double? _pointerAngle;
    private double _rotation;
    private double _remainder;
    private double _turning;
    private ulong _lastMovement;

    /// <summary>
    /// A wheel of <paramref name="transitionsPerTurn"/> contact changes a turn, calling
    /// <paramref name="turn"/> with changes, clockwise positive, and changes per second.
    /// </summary>
    public RotaryWheel(int transitionsPerTurn, Action<int, int> turn)
    {
        _transitionsPerTurn = transitionsPerTurn;
        _turn = turn;
        Width = 124;
        Height = 124;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);
        double radius = Math.Min(Bounds.Width, Bounds.Height) / 2;
        var edge = new Pen(new SolidColorBrush(Color.Parse(_pointer is null ? "#627898" : "#A7C3FF")));
        context.DrawEllipse(new SolidColorBrush(Color.Parse("#25344B")), edge, center, radius - 1, radius - 1);
        using (context.PushTransform(Matrix.CreateRotation(_rotation) * Matrix.CreateTranslation(center)))
        {
            var ridge = new Pen(new SolidColorBrush(Color.Parse("#4B607E")), 2);
            for (int index = 0; index < 24; index++)
            {
                using (context.PushTransform(Matrix.CreateRotation(index * Math.PI / 12)))
                {
                    context.DrawLine(ridge, new Point(radius - 8, 0), new Point(radius - 3, 0));
                }
            }
            context.DrawEllipse(new SolidColorBrush(Color.Parse("#46618A")), new Pen(new SolidColorBrush(Color.Parse("#91AACD"))),
                default, radius * 0.6, radius * 0.6);
            var grip = new Rect(-radius * 0.72, -radius * 0.17, radius * 1.44, radius * 0.34);
            context.DrawRectangle(new SolidColorBrush(Color.Parse("#82A0C8")), new Pen(new SolidColorBrush(Color.Parse("#BED2ED"))),
                new RoundedRect(grip, grip.Height / 2));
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
            _lastMovement = e.Timestamp;
            _turning = 0;
            InvalidateVisual();
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (e.Pointer == _pointer)
        {
            Follow(AngleAt(e.GetPosition(this)), e.Timestamp);
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.Pointer == _pointer)
        {
            _pointer = null;
            e.Pointer.Capture(null);
            InvalidateVisual();
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (e.Pointer == _pointer)
        {
            _pointer = null;
            InvalidateVisual();
        }
    }

    private void Follow(double? angle, ulong time)
    {
        double gap = time > _lastMovement ? Math.Min(LongestGap, time - _lastMovement) : 0;
        _lastMovement = time;
        double? previous = _pointerAngle;
        _pointerAngle = angle;
        if (angle is not { } to || previous is not { } from || to == from)
        {
            return;
        }
        double change = Math.IEEERemainder(to - from, 2 * Math.PI);
        _turning += gap;
        _rotation = Math.IEEERemainder(_rotation + change, 2 * Math.PI);
        InvalidateVisual();
        _remainder += change * _transitionsPerTurn / (2 * Math.PI);
        // Rounding must not hold back a step that is all but complete.
        int steps = (int)(_remainder + Math.Sign(_remainder) * 1e-9);
        if (steps != 0)
        {
            _remainder -= steps;
            double elapsed = Math.Clamp(_turning, 1, LongestStep);
            _turning = 0;
            _turn(steps, (int)Math.Clamp(Math.Round(Math.Abs(steps) * 1000 / elapsed), 1, FastestSpeed));
        }
    }

    // Near the middle the direction means nothing.
    private double? AngleAt(Point point)
    {
        double x = point.X - Bounds.Width / 2;
        double y = point.Y - Bounds.Height / 2;
        return Math.Sqrt(x * x + y * y) < Bounds.Width / 2 * 0.22 ? null : Math.Atan2(y, x);
    }
}
