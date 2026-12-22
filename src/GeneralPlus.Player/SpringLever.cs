// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace GeneralPlus.Player;

/// <summary>A lever dragged to either side, which springs back to the middle when let go.</summary>
internal sealed class SpringLever : Control
{
    // Closer to the middle than this, the lever touches neither contact.
    private const double NeutralDegrees = 8;
    private const double PivotHeight = 18;
    private readonly double _travel;
    private readonly Action<int, bool> _hold;
    private IPointer? _pointer;
    private double _angle;
    private int _side = -1;

    /// <summary>
    /// A lever turning <paramref name="travel"/> degrees each way, calling <paramref name="hold"/>
    /// with a side, 0 left and 1 right, when it reaches or leaves it.
    /// </summary>
    public SpringLever(double travel, Action<int, bool> hold)
    {
        _travel = travel;
        _hold = hold;
        Width = 120;
        Height = 100;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    /// <summary>Show the lever pushed to a side by its key.</summary>
    public void ShowKey(int side, bool down)
    {
        if (_pointer is null)
        {
            Turn(!down ? 0 : side == 0 ? -_travel : _travel);
        }
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        // The whole control takes the pointer, not only the arm.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        var pivot = new Point(Bounds.Width / 2, PivotHeight);
        context.DrawEllipse(new SolidColorBrush(Color.Parse("#64748B")), null, pivot, 14, 14);
        using (context.PushTransform(Matrix.CreateRotation(-_angle * Math.PI / 180) * Matrix.CreateTranslation(pivot)))
        {
            context.DrawRectangle(new SolidColorBrush(Color.Parse("#5995B9")), null, new RoundedRect(new Rect(-7, 0, 14, 64), 7));
            context.DrawEllipse(new SolidColorBrush(Color.Parse("#A4D5EF")), null, new Point(0, 57), 12, 12);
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
            Follow(e.GetPosition(this));
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (e.Pointer == _pointer)
        {
            Follow(e.GetPosition(this));
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.Pointer == _pointer)
        {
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

    private void Follow(Point point)
    {
        double angle = Math.Atan2(point.X - Bounds.Width / 2, Math.Max(0, point.Y - PivotHeight)) * 180 / Math.PI;
        Turn(Math.Clamp(angle, -_travel, _travel));
        SetSide(Math.Abs(angle) < NeutralDegrees ? -1 : angle < 0 ? 0 : 1);
    }

    private void Release()
    {
        if (_pointer is not null)
        {
            _pointer = null;
            Turn(0);
            SetSide(-1);
        }
    }

    private void Turn(double angle)
    {
        _angle = angle;
        InvalidateVisual();
    }

    private void SetSide(int side)
    {
        if (side == _side)
        {
            return;
        }
        if (_side >= 0)
        {
            _hold(_side, false);
        }
        _side = side;
        if (side >= 0)
        {
            _hold(side, true);
        }
    }
}
