// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace GeneralPlus.Player;

/// <summary>A lever dragged to either side, which springs back to the middle when let go.</summary>
internal sealed partial class SpringLever : Control
{
    // Closer to the middle than this, the lever touches neither contact.
    private const double NeutralDegrees = 8;
    // The picture is drawn around the point the lever turns about, this far from its top left.
    private const double PivotX = 60;
    private const double PivotHeight = 47;
    private static readonly Geometry Plate = Geometry.Parse(
        "M-33.7 28.3 A44 44 0 1 1 33.7 28.3 L54 50 Q57.5 54.5 53 58 A84 84 0 0 1 -53 58 Q-57.5 54.5 -54 50 Z");
    private static readonly Geometry Arm = Geometry.Parse("M-11 32.2 A34 34 0 1 1 11 32.2 V65 A11 11 0 0 1 -11 65 Z");
    private static readonly Geometry[] Arrows =
    [
        Geometry.Parse("M-4 18.6 A19 19 0 0 1 -16.1 10.1 M-16.4 15.6 L-16.1 10.1 L-11 12.3"),
        Geometry.Parse("M4 18.6 A19 19 0 0 0 16.1 10.1 M16.4 15.6 L16.1 10.1 L11 12.3")
    ];
    private static readonly IBrush PlateFill = Brush.Parse("#232D3F");
    private static readonly IBrush ArmFill = Brush.Parse("#A7C3FF");
    private static readonly IBrush CapFill = Brush.Parse("#1B212D");
    private static readonly IPen PlateEdge = new Pen(Brush.Parse("#4B607E"), 1.5);
    private static readonly IPen ArmEdge = new Pen(CapFill, 1.5);
    private static readonly IPen Arrow = new Pen(Brush.Parse("#8D99AD"), 2.4, null, PenLineCap.Round, PenLineJoin.Round);
    private static readonly IPen HeldArrow = new Pen(ArmFill, 2.4, null, PenLineCap.Round, PenLineJoin.Round);
    private readonly Transitions _spring = [new DoubleTransition { Property = AngleProperty, Duration = TimeSpan.FromMilliseconds(110) }];
    private readonly double _travel;
    private readonly Action<int, bool> _hold;
    private IPointer? _pointer;
    private int _side = -1;
    private int _shownSide = -1;

    /// <summary>How far the handle is swung, in degrees; negative to the left.</summary>
    [GeneratedStyledProperty]
    public partial double Angle { get; set; }

    /// <summary>The side shown as held changed: 0 left, 1 right, -1 neither.</summary>
    public event Action<int>? SideShown;

    static SpringLever()
    {
        AffectsRender<SpringLever>(AngleProperty);
    }

    /// <summary>
    /// A lever turning <paramref name="travel"/> degrees each way, calling <paramref name="hold"/>
    /// with a side, 0 left and 1 right, when it reaches or leaves it.
    /// </summary>
    public SpringLever(double travel, Action<int, bool> hold)
    {
        _travel = travel;
        _hold = hold;
        Width = 120;
        Height = 134;
        Transitions = _spring;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    /// <summary>Show the lever pushed to a side by its key.</summary>
    public void ShowKey(int side, bool down)
    {
        if (_pointer is null)
        {
            Angle = !down ? 0 : side == 0 ? -_travel : _travel;
            ShowSide(down ? side : -1);
        }
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        // The whole control takes the pointer, not only the arm.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        using (context.PushTransform(Matrix.CreateTranslation(PivotX, PivotHeight)))
        {
            context.DrawGeometry(PlateFill, PlateEdge, Plate);
            using (context.PushTransform(Matrix.CreateRotation(-Angle * Math.PI / 180)))
            {
                context.DrawGeometry(ArmFill, ArmEdge, Arm);
            }
            context.DrawEllipse(CapFill, null, default, 26, 26);
            for (int side = 0; side < Arrows.Length; side++)
            {
                context.DrawGeometry(null, side == _shownSide ? HeldArrow : Arrow, Arrows[side]);
            }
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
            Transitions = null;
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
        double angle = Math.Atan2(point.X - PivotX, Math.Max(0, point.Y - PivotHeight)) * 180 / Math.PI;
        Angle = Math.Clamp(angle, -_travel, _travel);
        SetSide(Math.Abs(angle) < NeutralDegrees ? -1 : angle < 0 ? 0 : 1);
    }

    private void Release()
    {
        if (_pointer is not null)
        {
            _pointer = null;
            Transitions = _spring;
            Angle = 0;
            SetSide(-1);
        }
    }

    private void ShowSide(int side)
    {
        if (side != _shownSide)
        {
            _shownSide = side;
            InvalidateVisual();
            SideShown?.Invoke(side);
        }
    }

    private void SetSide(int side)
    {
        ShowSide(side);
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
