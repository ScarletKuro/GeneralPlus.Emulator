// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace GeneralPlus.Player;

/// <summary>
/// A straw in its cup: dragged from side to side it stirs, dragged down it is pushed, and let go it
/// stands up again.
/// </summary>
internal sealed partial class Straw : Control
{
    /// <summary>The input of a push; 0 and 1 lean left and right.</summary>
    public const int Push = 3;

    // Pointer travel at which a contact closes and, coming back, opens again. Pushing takes
    // more, so that stirring in an arc does not push.
    private const double LeanCloses = 14;
    private const double LeanOpens = 8;
    private const double PushCloses = 26;
    private const double PushOpens = 16;
    private const double FullLean = 36;
    private const double Degrees = 24;
    private const double DepthTravel = 16;
    // The hole in the lid, which the straw leans about.
    private const double HoleX = 60;
    private const double HoleY = 63;
    private static readonly Geometry Cup = Geometry.Parse("M22 66 H98 L89 123 Q88 130 81 130 H39 Q32 130 31 123 Z");
    private static readonly Geometry Lid = Geometry.Parse(
        "M20 58 H50 V68 H20 A5 5 0 0 1 20 58 Z M70 58 H100 A5 5 0 0 1 100 68 H70 Z");
    private static readonly Geometry[] Arrows = [Geometry.Parse("M18 22 L10 30 L18 38"), Geometry.Parse("M102 22 L110 30 L102 38")];
    private static readonly Point[] Pearls = [new(44, 118), new(60, 120), new(76, 118), new(51, 106), new(69, 106)];
    private static readonly IBrush CupFill = Brush.Parse("#232D3F");
    private static readonly IBrush LidFill = Brush.Parse("#4B607E");
    private static readonly IBrush PearlFill = Brush.Parse("#0F1623");
    private static readonly IBrush TubeFill = Brush.Parse("#A7C3FF");
    private static readonly IPen CupEdge = new Pen(LidFill, 1.5);
    private static readonly IPen TubeEdge = new Pen(Brush.Parse("#1B212D"), 1.5);
    private static readonly IPen Arrow = new Pen(Brush.Parse("#8D99AD"), 2.4, null, PenLineCap.Round, PenLineJoin.Round);
    private static readonly IPen HeldArrow = new Pen(TubeFill, 2.4, null, PenLineCap.Round, PenLineJoin.Round);
    private readonly Transitions _spring =
    [
        new DoubleTransition { Property = LeanProperty, Duration = TimeSpan.FromMilliseconds(110) },
        new DoubleTransition { Property = DepthProperty, Duration = TimeSpan.FromMilliseconds(110) }
    ];
    private readonly Action<int, bool> _hold;
    private readonly bool[] _keys = new bool[4];
    private IPointer? _pointer;
    private Point _start;
    private int _side = -1;
    private bool _pushed;
    private bool _stirringShown;
    private bool _pushShown;

    /// <summary>How far the straw leans, from -1 left to 1 right.</summary>
    [GeneratedStyledProperty]
    public partial double Lean { get; set; }

    /// <summary>How far the straw is pushed down, from 0 to 1.</summary>
    [GeneratedStyledProperty]
    public partial double Depth { get; set; }

    /// <summary>Whether the straw is shown leaning, and shown pushed, changed.</summary>
    public event Action<bool, bool>? HeldShown;

    static Straw()
    {
        AffectsRender<Straw>(LeanProperty, DepthProperty);
    }

    /// <summary>A straw calling <paramref name="hold"/> with 0 left, 1 right or <see cref="Push"/> when it reaches or leaves it.</summary>
    public Straw(Action<int, bool> hold)
    {
        _hold = hold;
        Width = 120;
        Height = 134;
        Transitions = _spring;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    /// <summary>Show the straw moved by a direction's key: 0 left, 1 right or <see cref="Push"/>.</summary>
    public void ShowKey(int direction, bool down)
    {
        _keys[direction] = down;
        if (_pointer is null)
        {
            Lean = (_keys[1] ? 1 : 0) - (_keys[0] ? 1 : 0);
            Depth = _keys[Push] ? 1 : 0;
            Show(Lean != 0, _keys[Push]);
        }
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        // The whole control takes the pointer, not only the straw.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        context.DrawGeometry(CupFill, CupEdge, Cup);
        foreach (Point pearl in Pearls)
        {
            context.DrawEllipse(PearlFill, null, pearl, 7, 7);
        }
        using (context.PushTransform(Matrix.CreateTranslation(-HoleX, -HoleY + (Depth * DepthTravel))
            * Matrix.CreateRotation(Lean * Degrees * Math.PI / 180) * Matrix.CreateTranslation(HoleX, HoleY)))
        {
            context.DrawRectangle(TubeFill, TubeEdge, new Rect(53, 4, 14, 96), 4, 4);
        }
        context.DrawGeometry(LidFill, null, Lid);
        foreach (Geometry arrow in Arrows)
        {
            context.DrawGeometry(null, _stirringShown ? HeldArrow : Arrow, arrow);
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
            _start = e.GetPosition(this);
            e.Pointer.Capture(this);
            Transitions = null;
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (e.Pointer == _pointer)
        {
            Follow(e.GetPosition(this) - _start);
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

    private void Follow(Vector drag)
    {
        int side = drag.X < 0 ? 0 : 1;
        SetSide(Math.Abs(drag.X) >= (side == _side ? LeanOpens : LeanCloses) ? side : -1);
        SetPushed(_pushed ? drag.Y >= PushOpens : drag.Y >= PushCloses && drag.Y > Math.Abs(drag.X));
        Lean = Math.Clamp(drag.X / FullLean, -1, 1);
        Depth = Math.Clamp(drag.Y / PushCloses, 0, 1);
        Show(_side >= 0, _pushed);
    }

    private void Release()
    {
        if (_pointer is not null)
        {
            _pointer = null;
            Transitions = _spring;
            Lean = 0;
            Depth = 0;
            SetSide(-1);
            SetPushed(false);
            Show(false, false);
        }
    }

    private void Show(bool stirring, bool pushed)
    {
        if (stirring != _stirringShown || pushed != _pushShown)
        {
            _stirringShown = stirring;
            _pushShown = pushed;
            InvalidateVisual();
            HeldShown?.Invoke(stirring, pushed);
        }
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

    private void SetPushed(bool pushed)
    {
        if (pushed != _pushed)
        {
            _pushed = pushed;
            _hold(Push, pushed);
        }
    }
}
