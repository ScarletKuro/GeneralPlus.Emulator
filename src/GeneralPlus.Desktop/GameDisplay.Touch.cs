// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Desktop;

internal sealed partial class GameDisplay
{
    private bool _touchHeld;
    private int _touchRegion;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool TouchEnabled { get; set; }
    public event Action<int>? TouchRegionChanged;

    public void CancelTouch()
    {
        _touchHeld = false;
        SetTouchRegion(0);
        Capture = false;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!TouchEnabled || e.Button != MouseButtons.Left || RegionAt(e.Location) == 0)
        {
            return;
        }
        _touchHeld = true;
        Capture = true;
        SetTouchRegion(RegionAt(e.Location));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_touchHeld)
        {
            SetTouchRegion(RegionAt(e.Location));
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left)
        {
            CancelTouch();
        }
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture)
        {
            _touchHeld = false;
            SetTouchRegion(0);
        }
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (_touchHeld)
        {
            CancelTouch();
        }
    }

    private void SetTouchRegion(int region)
    {
        if (region != _touchRegion)
        {
            _touchRegion = region;
            TouchRegionChanged?.Invoke(region);
        }
    }

    private int RegionAt(Point point)
    {
        int scale = Math.Max(1, Math.Min(ClientSize.Width / _image.Width, ClientSize.Height / _image.Height));
        int width = scale * _image.Width;
        int height = scale * _image.Height;
        int x = point.X - (ClientSize.Width - width) / 2;
        int y = point.Y - (ClientSize.Height - height) / 2;
        if (x < 0 || y < 0 || x >= width || y >= height)
        {
            return 0;
        }
        return 1 + (x >= width / 2 ? 1 : 0) + (y >= height / 2 ? 2 : 0);
    }
}
