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
/// Drawn and measured like the web interface's (TiltControl.razor, tilt.js).
/// </summary>
internal sealed partial class TiltBar : Control
{
    private const double Travel = 37;
    private const double LeanDegrees = 32;
    private static readonly IBrush TrackFill = Brush.Parse("#1B2535");
    private static readonly IBrush DeviceFill = Brush.Parse("#5C7093");
    private static readonly IBrush ScreenFill = Brush.Parse("#0B111B");
    private static readonly IPen TrackEdge = new Pen(Brush.Parse("#4B607E"), 1.5);
    private static readonly IPen Accent = new Pen(Brush.Parse("#A7C3FF"), 1.5);
    private static readonly IPen Arrow = new Pen(Brush.Parse("#61728A"), 2.4, null, PenLineCap.Round, PenLineJoin.Round);
    private static readonly Geometry[] Arrows = [Geometry.Parse("M-49 -6 L-55 0 L-49 6"), Geometry.Parse("M49 -6 L55 0 L49 6")];
    private readonly Transitions _spring = [new DoubleTransition { Property = LeanProperty, Duration = TimeSpan.FromMilliseconds(110) }];
    private readonly Action<int> _tilt;
    private readonly HashSet<int> _keys = [];
    private IPointer? _pointer;
    private double _start;
    private int _percent;

    /// <summary>How far the device leans, from -1 (left) to 1 (right).</summary>
    [GeneratedStyledProperty]
    public partial double Lean { get; set; }

    static TiltBar()
    {
        AffectsRender<TiltBar>(LeanProperty);
    }

    /// <param name="tilt">Receives the lean in percent, negative to the left.</param>
    public TiltBar(Action<int> tilt)
    {
        _tilt = tilt;
        Width = 132;
        Height = 44;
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

    /// <summary>Lets go and straightens, as when the device is turned over.</summary>
    public void LetGo()
    {
        _keys.Clear();
        Release();
        Lean = 0;
    }

    public override void Render(DrawingContext context)
    {
        using (context.PushTransform(Matrix.CreateTranslation(Width / 2, Height / 2)))
        {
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

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_pointer is null && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            e.Handled = true;
            _pointer = e.Pointer;
            _start = e.GetPosition(this).X;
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
            LeanTo(Math.Clamp((e.GetPosition(this).X - _start) / Travel, -1, 1));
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
            LeanTo(0);
            InvalidateVisual();
        }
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
