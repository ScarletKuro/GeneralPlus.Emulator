// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

namespace GeneralPlus.Player;

/// <summary>A sword to flick to one of four sides or to spin in circles.</summary>
internal sealed class SwingPad : Control
{
    private const double Middle = 66;
    // How long the picture shows a swing.
    private static readonly TimeSpan Shown = TimeSpan.FromMilliseconds(200);
    private static readonly IBrush PadFill = Brush.Parse("#1B2535");
    private static readonly IBrush Accent = Brush.Parse("#A7C3FF");
    private static readonly IBrush BladeFill = Brush.Parse("#5C7093");
    private static readonly IPen PadEdge = new Pen(Brush.Parse("#4B607E"), 1.5);
    private static readonly IPen TouchedEdge = new Pen(Accent, 1.5);
    private static readonly IPen Mark = new Pen(Brush.Parse("#61728A"), 2.4, null, PenLineCap.Round, PenLineJoin.Round);
    private static readonly IPen SwungMark = new Pen(Accent, 2.4, null, PenLineCap.Round, PenLineJoin.Round);
    private static readonly IPen Hilt = new Pen(Accent, 5, null, PenLineCap.Round);
    private static readonly Geometry Blade = Geometry.Parse("M-4.5 14 V-32 L0 -39 L4.5 -32 V14 Z");
    // Left, right, up and down, from the middle.
    private static readonly Geometry[] Marks =
    [
        Geometry.Parse("M-51 -5 L-56 0 L-51 5"),
        Geometry.Parse("M51 -5 L56 0 L51 5"),
        Geometry.Parse("M-5 -51 L0 -56 L5 -51"),
        Geometry.Parse("M-5 51 L0 56 L5 51")
    ];

    private readonly Action<SwordMove> _send;
    private readonly SwordStroke _stroke = new(2 * Middle);
    private readonly DispatcherTimer _shown = new();
    private readonly List<SwordMove> _keys = [];
    private IPointer? _pointer;
    private SwordMove _move = SwordMove.None;

    /// <summary>A pad calling <paramref name="send"/> for each swing, and at each half turn of a circle.</summary>
    public SwingPad(Action<SwordMove> send)
    {
        _send = send;
        Width = 2 * Middle;
        Height = 2 * Middle;
        Cursor = new Cursor(StandardCursorType.Hand);
        _shown.Tick += (_, _) => Show(SwordMove.None);
    }

    /// <summary>Shows what a key does to the sword.</summary>
    public void ShowKey(SwordMove move, bool down)
    {
        _keys.Remove(move);
        if (down)
        {
            _keys.Add(move);
        }
        InvalidateVisual();
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        SwordMove move = _move != SwordMove.None || _keys.Count == 0 ? _move : _keys[^1];
        context.DrawRectangle(PadFill, _pointer is not null ? TouchedEdge : PadEdge, new Rect(1, 1, (2 * Middle) - 2, (2 * Middle) - 2), 30, 30);
        using (context.PushTransform(Matrix.CreateTranslation(Middle, Middle)))
        {
            for (int side = 0; side < Marks.Length; side++)
            {
                context.DrawGeometry(null, move == SwordMove.Spin || (int)move == side ? SwungMark : Mark, Marks[side]);
            }
            (double degrees, double lift) = move switch
            {
                SwordMove.Left => (-55, 0),
                SwordMove.Right => (55, 0),
                SwordMove.Up => (0, -9),
                SwordMove.Down => (0, 12),
                SwordMove.Spin => (180, 0),
                _ => (0, 0)
            };
            using (context.PushTransform(Matrix.CreateRotation(degrees * Math.PI / 180) * Matrix.CreateTranslation(0, lift)))
            {
                context.DrawGeometry(BladeFill, TouchedEdge, Blade);
                context.DrawLine(Hilt, new Point(-13, 16), new Point(13, 16));
                context.DrawLine(Hilt, new Point(0, 18), new Point(0, 34));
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
            _stroke.Press(e.GetPosition(this));
            InvalidateVisual();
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
            // A quick flick may end further than its last reported movement.
            Follow(e.GetPosition(this));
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
        _shown.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    private void Follow(Point point)
    {
        SwordMove move = _stroke.Move(point);
        if (move != SwordMove.None)
        {
            Show(move);
            _send(move);
        }
    }

    private void LetGo()
    {
        _pointer = null;
        InvalidateVisual();
    }

    private void Show(SwordMove move)
    {
        _shown.Stop();
        _move = move;
        if (move != SwordMove.None)
        {
            _shown.Interval = move == SwordMove.Spin ? 3 * Shown : Shown;
            _shown.Start();
        }
        InvalidateVisual();
    }
}
