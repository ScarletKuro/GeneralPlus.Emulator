// SPDX-License-Identifier: GPL-2.0-or-later
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace GeneralPlus.Desktop;

internal sealed class GameDisplay : Control
{
    private readonly Bitmap _image = new(128, 128, PixelFormat.Format32bppArgb);
    private readonly int[] _pixels = new int[128 * 128];

    public GameDisplay()
    {
        DoubleBuffered = true;
        BackColor = Color.FromArgb(20, 23, 29);
        Dock = DockStyle.Fill;
        TabStop = false;
        AccessibleName = "Game display";
    }

    public void Present(uint[] pixels)
    {
        Buffer.BlockCopy(pixels, 0, _pixels, 0, _pixels.Length * 4);
        BitmapData data = _image.LockBits(new Rectangle(0, 0, 128, 128),
            ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            Marshal.Copy(_pixels, 0, data.Scan0, _pixels.Length);
        }
        finally
        {
            _image.UnlockBits(data);
        }
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        int scale = Math.Max(1, Math.Min(ClientSize.Width, ClientSize.Height) / 128);
        int size = scale * 128;
        var destination = new Rectangle((ClientSize.Width - size) / 2, (ClientSize.Height - size) / 2, size, size);
        e.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
        e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
        e.Graphics.DrawImage(_image, destination, 0, 0, 128, 128, GraphicsUnit.Pixel);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _image.Dispose();
        }
        base.Dispose(disposing);
    }
}
