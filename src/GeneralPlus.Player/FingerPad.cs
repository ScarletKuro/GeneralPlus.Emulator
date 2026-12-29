// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using GeneralPlus.Hosting;

namespace GeneralPlus.Player;

/// <summary>A small touchpad for the finger a device senses: touch it to press, drag to rub.</summary>
internal sealed class FingerPad : Control
{
    private const double Middle = 66;
    // Taking a finger out of the device takes a moment, and firmware misses a shorter visit.
    private static readonly TimeSpan Withdrawal = TimeSpan.FromMilliseconds(500);
    private static readonly IBrush PadFill = Brush.Parse("#1B2535");
    private static readonly IBrush DotFill = Brush.Parse("#33435C");
    private static readonly IBrush BumpFill = new RadialGradientBrush
    {
        GradientOrigin = new RelativePoint(0.38, 0.3, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.Parse("#5C7093"), 0), new GradientStop(Color.Parse("#2B3A54"), 1) }
    };
    private static readonly IBrush Accent = Brush.Parse("#A7C3FF");
    private static readonly IBrush FingerFill = Brush.Parse("#66A7C3FF");
    private static readonly IPen PadEdge = new Pen(Brush.Parse("#4B607E"), 1.5);
    private static readonly IPen TouchedEdge = new Pen(Accent, 1.5);
    private static readonly IPen Mark = new Pen(Brush.Parse("#61728A"), 2.4, null, PenLineCap.Round, PenLineJoin.Round);
    private static readonly IPen ClosedMark = new Pen(Accent, 2.4, null, PenLineCap.Round, PenLineJoin.Round);
    // Left, right, up and down, from the middle.
    private static readonly Geometry[] Marks =
    [
        Geometry.Parse("M-51 -5 L-56 0 L-51 5"),
        Geometry.Parse("M51 -5 L56 0 L51 5"),
        Geometry.Parse("M-5 -51 L0 -56 L5 -51"),
        Geometry.Parse("M-5 51 L0 56 L5 51")
    ];
    private readonly Action<int, bool> _send;
    private readonly FingerTilt _tilt = new();
    private readonly DispatcherTimer _withdrawal;
    private readonly HashSet<string> _keys = [];
    private IPointer? _pointer;
    private Point _finger;
    private int _closed;
    private bool _inside;

    /// <summary>A pad calling <paramref name="send"/> with the input index of the finger or a contact, and whether it is down.</summary>
    public FingerPad(Action<int, bool> send)
    {
        _send = send;
        Width = 2 * Middle;
        Height = 2 * Middle;
        Cursor = new Cursor(StandardCursorType.Hand);
        _withdrawal = new DispatcherTimer { Interval = Withdrawal };
        _withdrawal.Tick += (_, _) => Leave();
    }

    /// <summary>Show the finger and lean its keys give.</summary>
    public void ShowKey(string code, bool down)
    {
        if (down ? _keys.Add(code) : _keys.Remove(code))
        {
            InvalidateVisual();
        }
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        bool touched = _pointer is not null || _keys.Contains("KeyV");
        int closed = _pointer is not null ? _closed : KeyContacts();
        Vector lean = _pointer is not null ? _tilt.Lean : KeyLean();
        Point finger = _pointer is not null ? _finger : new Point(lean.X * 26, lean.Y * 26);
        context.DrawRectangle(PadFill, touched ? TouchedEdge : PadEdge, new Rect(1, 1, (2 * Middle) - 2, (2 * Middle) - 2), 30, 30);
        using (context.PushTransform(Matrix.CreateTranslation(Middle, Middle)))
        {
            context.DrawEllipse(BumpFill, null, new Point(lean.X * 5, lean.Y * 5), closed != 0 ? 40 : 37, closed != 0 ? 40 : 37);
            for (int dot = 0; dot < 9; dot++)
            {
                context.DrawEllipse(DotFill, null, new Point((((dot % 3) - 1) * 15) + (lean.X * 5), (((dot / 3) - 1) * 15) + (lean.Y * 5)), 2, 2);
            }
            for (int side = 0; side < Marks.Length; side++)
            {
                context.DrawGeometry(null, ((closed >> side) & 1) != 0 ? ClosedMark : Mark, Marks[side]);
            }
            if (touched)
            {
                context.DrawEllipse(FingerFill, TouchedEdge, finger, 17, 17);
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
            Enter();
            Point point = FromMiddle(e);
            _tilt.Press(point, Middle);
            Follow(point);
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (e.Pointer == _pointer)
        {
            Point point = FromMiddle(e);
            _tilt.Move(point);
            Follow(point);
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.Pointer == _pointer)
        {
            Lift();
            e.Pointer.Capture(null);
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (e.Pointer == _pointer)
        {
            Lift();
        }
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Lift();
        Leave();
        base.OnDetachedFromVisualTree(e);
    }

    private Point FromMiddle(PointerEventArgs e) => e.GetPosition(this) - new Point(Middle, Middle);

    private void Follow(Point point)
    {
        const double Limit = Middle * 0.7;
        _finger = new Point(Math.Clamp(point.X, -Limit, Limit), Math.Clamp(point.Y, -Limit, Limit));
        Close(_tilt.Contacts);
        InvalidateVisual();
    }

    private void Lift()
    {
        if (_pointer is not null)
        {
            _pointer = null;
            _tilt.Release();
            Close(0);
            InvalidateVisual();
            _withdrawal.Start();
        }
    }

    private void Enter()
    {
        _withdrawal.Stop();
        if (!_inside)
        {
            _inside = true;
            _send(KeyboardMap.FingerContact, true);
        }
    }

    private void Leave()
    {
        _withdrawal.Stop();
        if (_inside)
        {
            _inside = false;
            _send(KeyboardMap.FingerContact, false);
        }
    }

    private void Close(int contacts)
    {
        int changed = contacts ^ _closed;
        _closed = contacts;
        for (int side = 0; side < Marks.Length; side++)
        {
            if (((changed >> side) & 1) != 0)
            {
                _send(KeyboardMap.FirstDirection + side, ((contacts >> side) & 1) != 0);
            }
        }
    }

    private int KeyContacts()
    {
        return Held("ArrowLeft") | (Held("ArrowRight") << 1) | (Held("ArrowUp") << 2) | (Held("ArrowDown") << 3);
    }

    private Vector KeyLean() => new(Held("ArrowRight") - Held("ArrowLeft"), Held("ArrowDown") - Held("ArrowUp"));

    private int Held(string code) => _keys.Contains(code) ? 1 : 0;
}
