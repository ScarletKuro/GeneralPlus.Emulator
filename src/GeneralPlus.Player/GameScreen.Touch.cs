// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Input;

namespace GeneralPlus.Player;

// The touch panel over the picture, of which the device tells four quadrants apart.
internal sealed partial class GameScreen
{
    private static readonly Cursor TouchCursor = new(StandardCursorType.Hand);
    private bool _acceptsTouch;
    private IPointer? _touch;
    private int _region;

    /// <summary>Raised with the touched quadrant, 1 to 4 from the upper left, or 0 on release.</summary>
    public event Action<int>? Touched;

    /// <summary>Whether the open device has a touch screen.</summary>
    public bool AcceptsTouch
    {
        get => _acceptsTouch;
        set
        {
            if (value != _acceptsTouch)
            {
                _acceptsTouch = value;
                Cursor = value ? TouchCursor : null;
                Release();
            }
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!_acceptsTouch || _touch is not null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed
            || RegionAt(e.GetPosition(this)) is not (> 0 and int region))
        {
            return;
        }
        _touch = e.Pointer;
        e.Pointer.Capture(this);
        SetRegion(region);
    }

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (e.Pointer == _touch)
        {
            SetRegion(RegionAt(e.GetPosition(this)));
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.Pointer == _touch)
        {
            Release();
            e.Pointer.Capture(null);
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (e.Pointer == _touch)
        {
            Release();
        }
    }

    private void Release()
    {
        _touch = null;
        SetRegion(0);
    }

    private void SetRegion(int region)
    {
        if (region != _region)
        {
            _region = region;
            Touched?.Invoke(region);
        }
    }

    // The bars beside the picture are not part of the panel.
    private int RegionAt(Point point)
    {
        if (_picture is null)
        {
            return 0;
        }
        Rect picture = PictureBounds(_picture.PixelSize);
        if (!picture.Contains(point))
        {
            return 0;
        }
        return 1 + (point.X >= picture.Center.X ? 1 : 0) + (point.Y >= picture.Center.Y ? 2 : 0);
    }
}
