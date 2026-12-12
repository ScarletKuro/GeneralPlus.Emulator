// SPDX-License-Identifier: GPL-2.0-or-later
using System.Drawing.Drawing2D;

namespace GeneralPlus.Desktop;

internal sealed class LeverDial : Control
{
    private bool _held;
    private double _angle;
    private int _direction;
    public event Action<int>? DirectionChanged;
    [System.ComponentModel.DefaultValue(35)]
    public int TravelDegrees { get; set; } = 35;

    public LeverDial()
    {
        Size = new Size(130, 84);
        DoubleBuffered = true;
        AccessibleName = "Flush lever";
        Cursor = Cursors.Hand;
        TabStop = false;
    }

    public void CancelGesture()
    {
        _held = false;
        Capture = false;
        SetAngle(0);
    }

    public void ShowDirection(int direction)
    {
        if (!_held)
        {
            _angle = direction * TravelDegrees;
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
        {
            return;
        }
        _held = true;
        Capture = true;
        MoveHandle(e.Location);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_held)
        {
            MoveHandle(e.Location);
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left)
        {
            CancelGesture();
        }
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture)
        {
            _held = false;
            SetAngle(0);
        }
    }

    private void MoveHandle(Point point)
    {
        SetAngle(Math.Clamp(Math.Atan2(point.X - Width / 2.0, Math.Max(0, point.Y - 18)) * 180 / Math.PI,
            -TravelDegrees, TravelDegrees));
    }

    private void SetAngle(double angle)
    {
        _angle = angle;
        int direction = Math.Abs(angle) < 8 ? 0 : Math.Sign(angle);
        if (direction != _direction)
        {
            _direction = direction;
            DirectionChanged?.Invoke(direction);
        }
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float x = Width / 2f;
        g.FillEllipse(Brushes.SlateGray, x - 13, 5, 26, 26);
        g.TranslateTransform(x, 18);
        g.RotateTransform((float)-_angle);
        using var arm = new Pen(Color.SteelBlue, 12) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(arm, 0, 0, 0, 48);
        g.FillEllipse(Brushes.LightSkyBlue, -10, 38, 20, 20);
    }
}
