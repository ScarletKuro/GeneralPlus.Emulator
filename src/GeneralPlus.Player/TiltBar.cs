// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using GeneralPlus.Devices;

namespace GeneralPlus.Player;

/// <summary>
/// Leans the device sideways while its picture is dragged; let go, it straightens up.
/// It can be drawn as a steering wheel, which may also be pulled down.
/// Drawn and measured like the web interface's (TiltControl.razor, SteeringControl.razor, tilt.js).
/// </summary>
internal sealed partial class TiltBar : Control
{
    private const double Travel = 37;
    private const double LeanDegrees = 32;
    private const double WheelTravel = 27;
    private const double WheelDegrees = 65;
    private const double PullTravel = 37;
    private const double PullAgainTravel = 16;
    private const double PullShown = 8;
    private static readonly IBrush TrackFill = Brush.Parse("#1B2535");
    private static readonly IBrush DeviceFill = Brush.Parse("#5C7093");
    private static readonly IBrush ScreenFill = Brush.Parse("#0B111B");
    private static readonly IPen TrackEdge = new Pen(Brush.Parse("#4B607E"), 1.5);
    private static readonly IPen Accent = new Pen(Brush.Parse("#A7C3FF"), 1.5);
    private static readonly IPen Arrow = new Pen(Brush.Parse("#61728A"), 2.4, null, PenLineCap.Round, PenLineJoin.Round);
    private static readonly Geometry[] Arrows = [Geometry.Parse("M-49 -6 L-55 0 L-49 6"), Geometry.Parse("M49 -6 L55 0 L49 6")];
    private static readonly IPen Rim = new Pen(Brush.Parse("#A7C3FF"), 7);
    private static readonly IPen Spokes = new Pen(DeviceFill, 5);
    private static readonly IPen Edge = new Pen(Brush.Parse("#A7C3FF"), 1.5);
    private static readonly Geometry[] WheelArrows =
        [Geometry.Parse("M-51 -6 L-57 0 L-51 6"), Geometry.Parse("M51 -6 L57 0 L51 6")];
    private static readonly Geometry PullArrow = Geometry.Parse("M-6 34 L0 39 L6 34");
    private readonly Transitions _spring = [new DoubleTransition { Property = LeanProperty, Duration = TimeSpan.FromMilliseconds(110) }];
    private readonly Action<int> _tilt;
    private readonly bool _wheel;
    private readonly Action? _pull;
    private readonly HashSet<int> _keys = [];
    private IPointer? _pointer;
    private Point _start;
    private double _down;
    private bool _pulled;
    private int _percent;

    /// <summary>How far the device leans, from -1 (left) to 1 (right).</summary>
    [GeneratedStyledProperty]
    public partial double Lean { get; set; }

    static TiltBar()
    {
        AffectsRender<TiltBar>(LeanProperty);
    }

    /// <param name="tilt">Receives the lean in percent, negative to the left.</param>
    /// <param name="wheel">Whether to draw a steering wheel instead of a leaning device.</param>
    /// <param name="pull">Called for each pull of a steering wheel; null for one that only turns.</param>
    public TiltBar(Action<int> tilt, bool wheel = false, Action? pull = null)
    {
        _tilt = tilt;
        _wheel = wheel;
        _pull = pull;
        Width = 132;
        Height = wheel ? 88 : 44;
        Transitions = _spring;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    /// <summary>Shows a key that leans the device: -1 to the left, 1 to the right.</summary>
    public void ShowKey(int direction, bool down)
    {
        if (down)
        {
            _keys.Add(direction);
        }
        else
        {
            _keys.Remove(direction);
        }
        if (_pointer is null)
        {
            Lean = _keys.Sum();
        }
    }

    /// <summary>Shows the key that pulls the steering wheel.</summary>
    public void ShowPullKey(bool down)
    {
        if (_pointer is null)
        {
            _down = down ? PullTravel : 0;
            InvalidateVisual();
        }
    }

    /// <summary>Lets go and straightens, as when the device is turned over.</summary>
    public void LetGo()
    {
        _keys.Clear();
        Release();
        Lean = 0;
        ShowPullKey(false);
    }

    public override void Render(DrawingContext context)
    {
        using (context.PushTransform(Matrix.CreateTranslation(Width / 2, Height / 2)))
        {
            if (_wheel)
            {
                DrawWheel(context);
                return;
            }
            context.DrawRectangle(TrackFill, _pointer is not null ? Accent : TrackEdge, new Rect(-65, -21, 130, 42), 21, 21);
            foreach (Geometry arrow in Arrows)
            {
                context.DrawGeometry(null, Arrow, arrow);
            }
            using (context.PushTransform(Matrix.CreateRotation(Lean * LeanDegrees * Math.PI / 180) * Matrix.CreateTranslation(Lean * Travel, 0)))
            {
                context.DrawRectangle(DeviceFill, Accent, new Rect(-16, -14, 32, 28), 9, 9);
                context.DrawRectangle(ScreenFill, null, new Rect(-8, -8, 16, 13), 2, 2);
            }
        }
    }

    private void DrawWheel(DrawingContext context)
    {
        context.DrawRectangle(TrackFill, _pointer is not null ? Accent : TrackEdge, new Rect(-65, -43, 130, 86), 43, 43);
        foreach (Geometry arrow in WheelArrows)
        {
            context.DrawGeometry(null, Arrow, arrow);
        }
        if (_pull is not null)
        {
            context.DrawGeometry(null, Arrow, PullArrow);
        }
        Matrix turned = Matrix.CreateRotation(Lean * WheelDegrees * Math.PI / 180);
        double down = Math.Clamp(_down / PullTravel, 0, 1) * PullShown;
        using (context.PushTransform(turned * Matrix.CreateTranslation(Lean * WheelTravel, down)))
        {
            context.DrawEllipse(null, Rim, new Point(0, 0), 25, 25);
            context.DrawLine(Spokes, new Point(-22, 0), new Point(22, 0));
            context.DrawLine(Spokes, new Point(0, 0), new Point(0, 22));
            context.DrawEllipse(DeviceFill, Edge, new Point(0, 0), 7, 7);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_pointer is null && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            e.Handled = true;
            _pointer = e.Pointer;
            _start = e.GetPosition(this);
            e.Pointer.Capture(this);
            Transitions = null;
            InvalidateVisual();
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (e.Pointer == _pointer)
        {
            Vector moved = e.GetPosition(this) - _start;
            LeanTo(Math.Clamp(moved.X / Travel, -1, 1));
            if (_pull is not null)
            {
                PullTo(_pull, moved);
            }
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.Pointer == _pointer)
        {
            Release();
            e.Pointer.Capture(null);
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (e.Pointer == _pointer)
        {
            Release();
        }
    }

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
            Transitions = _spring;
            _down = 0;
            _pulled = false;
            LeanTo(0);
            InvalidateVisual();
        }
    }

    // A hand that steers far also drifts down, so a pull has to go further down than sideways.
    private void PullTo(Action pull, Vector moved)
    {
        _down = moved.Y;
        if (!_pulled && _down >= PullTravel && _down > Math.Abs(moved.X))
        {
            _pulled = true;
            pull();
        }
        else if (_pulled && _down < PullAgainTravel)
        {
            _pulled = false;
        }
        InvalidateVisual();
    }

    private void LeanTo(double lean)
    {
        Lean = lean;
        int percent = (int)Math.Round(lean * MotionInput.MaximumTilt);
        if (percent != _percent)
        {
            _percent = percent;
            _tilt(percent);
        }
    }
}
