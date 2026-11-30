// SPDX-License-Identifier: GPL-2.0-or-later
using System.Drawing.Drawing2D;

namespace GeneralPlus.Desktop;

internal sealed class FingerPad : Control
{
    private Point _finger;
    private bool _held;
    public event Action<bool>? FingerHeld;
    public event Action<int>? DirectionsChanged;

    public FingerPad()
    {
        Width = 130;
        Height = 84;
        DoubleBuffered = true;
        AccessibleName = "Finger joystick";
        BackColor = Color.FromArgb(245, 225, 238);
        Cursor = Cursors.Hand;
        TabStop = false;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left)
        {
            _held = true;
            Capture = true;
            FingerHeld?.Invoke(true);
            MoveFinger(e.Location);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_held)
        {
            MoveFinger(e.Location);
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left)
        {
            Capture = false;
            ReleaseFinger();
        }
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture)
        {
            ReleaseFinger();
        }
    }

    private void MoveFinger(Point point)
    {
        _finger = new Point(Math.Clamp(point.X, 0, Width - 1), Math.Clamp(point.Y, 0, Height - 1));
        int horizontal = _finger.X - Width / 2;
        int vertical = _finger.Y - Height / 2;
        int directions = 0;
        if (horizontal < -Width / 6)
        {
            directions |= 1;
        }
        if (horizontal > Width / 6)
        {
            directions |= 2;
        }
        if (vertical < -Height / 6)
        {
            directions |= 4;
        }
        if (vertical > Height / 6)
        {
            directions |= 8;
        }
        DirectionsChanged?.Invoke(directions);
        Invalidate();
    }

    private void ReleaseFinger()
    {
        if (!_held)
        {
            return;
        }
        _held = false;
        DirectionsChanged?.Invoke(0);
        FingerHeld?.Invoke(false);
        Invalidate();
    }

    public void CancelGesture()
    {
        Capture = false;
        ReleaseFinger();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var outline = new Pen(Color.FromArgb(180, 100, 150), 2);
        e.Graphics.DrawEllipse(outline, Width / 2 - 30, Height / 2 - 30, 60, 60);
        e.Graphics.DrawLine(outline, Width / 2, 8, Width / 2, Height - 8);
        e.Graphics.DrawLine(outline, 20, Height / 2, Width - 20, Height / 2);
        Point point = _held ? _finger : new Point(Width / 2, Height / 2);
        using var dot = new SolidBrush(_held ? Color.DeepPink : Color.Plum);
        e.Graphics.FillEllipse(dot, point.X - 7, point.Y - 7, 14, 14);
    }
}
