// SPDX-License-Identifier: GPL-2.0-or-later
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace GeneralPlus.Desktop;

internal sealed partial class GameDisplay : Control
{
    private Bitmap _image = new(128, 128, PixelFormat.Format32bppArgb);
    private int[] _pixels = new int[128 * 128];

    public GameDisplay()
    {
        DoubleBuffered = true;
        BackColor = Color.FromArgb(20, 23, 29);
        Dock = DockStyle.Fill;
        TabStop = false;
        AccessibleName = "Game display";
    }

    public void Present(uint[] pixels, int width = 128, int height = 128)
    {
        if (_image.Width != width || _image.Height != height)
        {
            var replacement = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            _image.Dispose();
            _image = replacement;
            _pixels = new int[width * height];
        }
        Buffer.BlockCopy(pixels, 0, _pixels, 0, _pixels.Length * 4);
        BitmapData data = _image.LockBits(new Rectangle(0, 0, width, height),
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
        int scale = Math.Max(1, Math.Min(ClientSize.Width / _image.Width, ClientSize.Height / _image.Height));
        int width = scale * _image.Width;
        int height = scale * _image.Height;
        var destination = new Rectangle((ClientSize.Width - width) / 2, (ClientSize.Height - height) / 2, width, height);
        e.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
        e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
        e.Graphics.DrawImage(_image, destination, 0, 0, _image.Width, _image.Height, GraphicsUnit.Pixel);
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
