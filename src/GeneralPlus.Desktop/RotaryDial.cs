// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace GeneralPlus.Desktop;

internal sealed class RotaryDial : Control
{
    private bool _held;
    private double? _previousAngle;
    private double _rotation;
    private double _remainder;
    private readonly RotaryTurnTimer _timer = new();

    [System.ComponentModel.DefaultValue(48)]
    public int TransitionsPerRevolution { get; set; } = 48;
    public event Action<int, int>? Turned;

    public RotaryDial()
    {
        Size = new Size(130, 84);
        DoubleBuffered = true;
        AccessibleName = "Rotating handle";
        BackColor = Color.FromArgb(230, 239, 250);
        Cursor = Cursors.Hand;
        TabStop = false;
    }

    public void CancelGesture()
    {
        _held = false;
        _previousAngle = null;
        Capture = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
        {
            return;
        }
        _held = true;
        _previousAngle = PointAngle(e.Location);
        _timer.Start(Now());
        Capture = true;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_held)
        {
            return;
        }
        double? angle = PointAngle(e.Location);
        if (angle is not double current || _previousAngle is not double previous)
        {
            _timer.Moved(Now(), turned: false);
            _previousAngle = angle;
            return;
        }
        double delta = current - previous;
        if (delta > Math.PI)
        {
            delta -= Math.Tau;
        }
        if (delta < -Math.PI)
        {
            delta += Math.Tau;
        }
        _previousAngle = current;
        _timer.Moved(Now(), turned: delta != 0);
        _rotation += delta;
        _remainder += delta * TransitionsPerRevolution / Math.Tau;
        int steps = (int)(_remainder + Math.Sign(_remainder) * 1e-9);
        if (steps != 0)
        {
            _remainder -= steps;
            Turned?.Invoke(steps, _timer.Speed(steps));
        }
        Invalidate();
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
            _previousAngle = null;
            Invalidate();
        }
    }

    private static double Now()
    {
        return Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
    }

    private double? PointAngle(Point point)
    {
        double x = point.X - Width / 2.0;
        double y = point.Y - Height / 2.0;
        return Math.Sqrt(x * x + y * y) < Math.Min(Width, Height) * 0.11 ? null : Math.Atan2(y, x);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics drawing = e.Graphics;
        drawing.SmoothingMode = SmoothingMode.AntiAlias;
        drawing.TranslateTransform(Width / 2f, Height / 2f);
        using var ring = new SolidBrush(Color.FromArgb(63, 83, 115));
        using var face = new SolidBrush(_held ? Color.FromArgb(139, 173, 217) : Color.FromArgb(168, 190, 219));
        using var outline = new Pen(Color.FromArgb(61, 93, 138), 2);
        drawing.FillEllipse(ring, -38, -38, 76, 76);
        drawing.FillEllipse(face, -31, -31, 62, 62);
        drawing.RotateTransform((float)(_rotation * 180 / Math.PI));
        using var grip = new Pen(Color.FromArgb(221, 234, 250), 13) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        drawing.DrawLine(outline, -27, 0, 27, 0);
        drawing.DrawLine(grip, -25, 0, 25, 0);
    }
}
