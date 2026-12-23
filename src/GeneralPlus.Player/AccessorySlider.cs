// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace GeneralPlus.Player;

/// <summary>
/// A picture of an accessory that is dragged into the device and out again. It stays where it is let go.
/// </summary>
internal abstract partial class AccessorySlider : Control
{
    /// <summary>The device's body.</summary>
    protected static readonly IBrush Device = Brush.Parse("#232D3F");
    /// <summary>The opening the accessory goes into.</summary>
    protected static readonly IBrush Slot = Brush.Parse("#0B111B");
    /// <summary>The device's edge.</summary>
    protected static readonly IPen Edge = new Pen(Brush.Parse("#4B607E"), 1.5);
    private static readonly IPen HeldEdge = new Pen(Brush.Parse("#A7C3FF"), 1.5);
    private readonly Transitions _slide = [new DoubleTransition { Property = ShownProperty, Duration = TimeSpan.FromMilliseconds(90) }];
    private readonly Vector _travel;
    private readonly int _maximum;
    private readonly Action<int, bool> _move;
    private IPointer? _pointer;
    private Point _start;
    private int _startDepth;
    private int _depth;

    /// <summary>Where the accessory is drawn, in steps.</summary>
    [GeneratedStyledProperty]
    public partial double Shown { get; set; }

    static AccessorySlider()
    {
        AffectsRender<AccessorySlider>(ShownProperty);
    }

    /// <summary>
    /// A picture of <paramref name="size"/> whose accessory moves by <paramref name="travel"/> over
    /// <paramref name="maximum"/> steps, calling <paramref name="move"/> with a depth and whether it
    /// was let go there.
    /// </summary>
    protected AccessorySlider(Size size, Vector travel, int maximum, Action<int, bool> move)
    {
        _travel = travel;
        _maximum = maximum;
        _move = move;
        Width = size.Width;
        Height = size.Height;
        Transitions = _slide;
    }

    /// <summary>Whether there is an accessory to drag.</summary>
    protected abstract bool HasAccessory { get; }

    /// <summary>The device's edge, lit while the accessory is held.</summary>
    protected IPen DeviceEdge => _pointer is null ? Edge : HeldEdge;

    /// <summary>Moves the drawing to where the accessory is.</summary>
    protected Matrix Position => Matrix.CreateTranslation(_travel * (Shown / _maximum));

    /// <summary>Show the accessory at a depth, unless it is being dragged.</summary>
    protected void ShowDepth(int depth)
    {
        if (_pointer is null)
        {
            _depth = depth;
            Shown = depth;
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_pointer is null && HasAccessory && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            e.Handled = true;
            _pointer = e.Pointer;
            e.Pointer.Capture(this);
            _start = e.GetPosition(this);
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
        // The part of the travel covered along its own direction.
        double moved = Vector.Dot(e.GetPosition(this) - _start, _travel) / _travel.SquaredLength;
        Shown = Math.Clamp(_startDepth + moved * _maximum, 0, _maximum);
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
