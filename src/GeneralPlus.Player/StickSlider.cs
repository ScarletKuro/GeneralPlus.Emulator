// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace GeneralPlus.Player;

/// <summary>
/// The chosen stick over the device's slot, dragged in and out. It stays where it is let go.
/// The web interface's StickControl.razor draws the same picture.
/// </summary>
internal sealed partial class StickSlider : Control
{
    // The picture is drawn on a grid of this size, in which the stick moves this far.
    private const double GridWidth = 72;
    private const double GridHeight = 150;
    private const double Travel = 78;
    private static readonly IBrush Device = Brush.Parse("#232D3F");
    private static readonly IBrush Slot = Brush.Parse("#0B111B");
    private static readonly IPen Edge = new Pen(Brush.Parse("#4B607E"), 1.5);
    private static readonly IPen HeldEdge = new Pen(Brush.Parse("#A7C3FF"), 1.5);
    private static readonly IPen Outline = new Pen(Brush.Parse("#8D99AD"), 1.5, new DashStyle([2, 2], 0));
    private readonly Transitions _slide = [new DoubleTransition { Property = ShownProperty, Duration = TimeSpan.FromMilliseconds(90) }];
    private readonly int _maximum;
    private readonly Action<int, bool> _move;
    private IPointer? _pointer;
    private Color? _color;
    private double _startY;
    private int _startDepth;
    private int _depth;

    /// <summary>Where the stick is drawn, in steps.</summary>
    [GeneratedStyledProperty]
    public partial double Shown { get; set; }

    static StickSlider()
    {
        AffectsRender<StickSlider>(ShownProperty);
    }

    /// <summary>
    /// A slider of <paramref name="maximum"/> steps, calling <paramref name="move"/> with a depth
    /// and whether the stick was let go there.
    /// </summary>
    public StickSlider(int maximum, Action<int, bool> move)
    {
        _maximum = maximum;
        _move = move;
        Width = GridWidth;
        Height = GridHeight;
        Transitions = _slide;
    }

    /// <summary>Show a stick of this colour, or an empty slot without one, at a depth.</summary>
    public void Show(Color? color, int depth)
    {
        if (_color != color)
        {
            _color = color;
            Cursor = color is null ? null : new Cursor(StandardCursorType.Hand);
            InvalidateVisual();
        }
        if (_pointer is null)
        {
            _depth = depth;
            Shown = depth;
        }
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        // The whole picture takes the pointer, not only the stick.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        IPen edge = _pointer is null ? Edge : HeldEdge;
        context.DrawRectangle(Device, edge, new RoundedRect(new Rect(3, 122, 66, 27), 11));
        context.DrawEllipse(Slot, Edge, new Point(36, 123), 15, 4);
        using (context.PushClip(new Rect(0, -2, GridWidth, 125)))
        using (context.PushTransform(Matrix.CreateTranslation(0, Shown / _maximum * Travel)))
        {
            DrawStick(context);
        }
    }

    private void DrawStick(DrawingContext context)
    {
        IBrush? fill = _color is { } color ? new SolidColorBrush(color) : null;
        IPen outline = _color is { } own ? new Pen(new SolidColorBrush(Darker(own)), 1.5) : Outline;
        context.DrawEllipse(null, fill is null ? Outline : new Pen(fill, 3), new Point(36, 7), 4.5, 4.5);
        // An outline's shaft starts below the head, as it would show through.
        double shaft = fill is null ? 44 : 36;
        context.DrawRectangle(fill, outline, new RoundedRect(new Rect(27, shaft, 18, 114 - shaft), 7));
        context.DrawEllipse(fill, outline, new Point(36, 27), 17, 17);
        for (int ridge = 0; fill is not null && ridge < 4; ridge++)
        {
            context.DrawLine(outline, new Point(32, 82 + 6 * ridge), new Point(40, 82 + 6 * ridge));
        }
    }

    private static Color Darker(Color color)
    {
        return Color.FromRgb((byte)(color.R * 0.62), (byte)(color.G * 0.62), (byte)(color.B * 0.62));
    }

    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_pointer is null && _color is not null && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            e.Handled = true;
            _pointer = e.Pointer;
            e.Pointer.Capture(this);
            _startY = e.GetPosition(this).Y;
            _startDepth = _depth;
            Transitions = null;
            InvalidateVisual();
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
        Shown = Math.Clamp(_startDepth + (e.GetPosition(this).Y - _startY) / Travel * _maximum, 0, _maximum);
        int step = (int)Math.Round(Shown);
        if (step != _depth)
        {
            _depth = step;
            _move(step, false);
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

    private void LetGo()
    {
        _pointer = null;
        Transitions = _slide;
        Shown = _depth;
        InvalidateVisual();
        _move(_depth, true);
    }
}
