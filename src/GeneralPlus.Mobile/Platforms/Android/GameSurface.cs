// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices;
using Android.Graphics;
using Color = Android.Graphics.Color;
using Paint = Android.Graphics.Paint;
using RectF = Android.Graphics.RectF;
using Android.Views;
using GeneralPlus.Hosting;

namespace GeneralPlus.Mobile;

/// <summary>
/// The native view behind the interface, and where on it the interface shows
/// the game screen. The emulation thread presents frames; the view and the
/// bounds come from the UI thread.
/// </summary>
internal sealed class GameSurface : IVideoOutput
{
    // The interface's background, painted around the game screen.
    private static readonly Color Background = Color.ParseColor("#10131A");
    private readonly Paint _paint = new() { FilterBitmap = false };
    private readonly Lock _gate = new();
    private SurfaceView? _view;
    private ScreenBounds _bounds;
    private bool _turnedOver;
    // Emulation thread only.
    private Bitmap? _frame;
    private int[] _pixels = [];

    /// <summary>Attaches the view the handler created, or detaches it with null.</summary>
    public void Attach(SurfaceView? view)
    {
        lock (_gate)
        {
            _view = view;
        }
    }

    public void SetBounds(ScreenBounds bounds)
    {
        lock (_gate)
        {
            _bounds = bounds;
        }
    }

    /// <summary>Draws the picture upside down, for a player who holds the phone that way.</summary>
    public void SetTurnedOver(bool turnedOver)
    {
        lock (_gate)
        {
            _turnedOver = turnedOver;
        }
    }

    /// <summary>
    /// Where a frame goes in device pixels: as large as fits in the bounds,
    /// keeping its shape, centered, as the page's canvas does (object-fit: contain).
    /// </summary>
    internal static RectF Fit(ScreenBounds bounds, int width, int height)
    {
        double scale = Math.Min(bounds.Width / width, bounds.Height / height);
        double left = bounds.X + ((bounds.Width - (width * scale)) / 2);
        double top = bounds.Y + ((bounds.Height - (height * scale)) / 2);
        double ratio = bounds.PixelRatio;
        return new RectF((float)(left * ratio), (float)(top * ratio),
            (float)((left + (width * scale)) * ratio), (float)((top + (height * scale)) * ratio));
    }

    /// <summary>Draws a frame fitted into the screen bounds; skipped while the surface is not ready.</summary>
    public void Present(ReadOnlySpan<uint> pixels, int width, int height)
    {
        if (_frame is null || _frame.Width != width || _frame.Height != height)
        {
            _frame?.Dispose();
            _frame = Bitmap.CreateBitmap(width, height, Bitmap.Config.Argb8888!)!;
            _pixels = new int[width * height];
        }
        // The machine's ARGB words are Android's bitmap pixels.
        MemoryMarshal.Cast<uint, int>(pixels).CopyTo(_pixels);
        _frame.SetPixels(_pixels, 0, width, 0, 0, width, height);
        Draw(_frame);
    }

    private void Draw(Bitmap frame)
    {
        SurfaceView? view;
        ScreenBounds bounds;
        bool turnedOver;
        lock (_gate)
        {
            view = _view;
            bounds = _bounds;
            turnedOver = _turnedOver;
        }
        ISurfaceHolder? holder = view?.Holder;
        if (holder?.Surface?.IsValid != true || bounds.Width <= 0)
        {
            return;
        }
        Canvas? canvas = holder.LockHardwareCanvas();
        if (canvas is null)
        {
            return;
        }
        try
        {
            canvas.DrawColor(Background);
            RectF place = Fit(bounds, frame.Width, frame.Height);
            if (turnedOver)
            {
                canvas.Rotate(180, place.CenterX(), place.CenterY());
            }
            canvas.DrawBitmap(frame, null, place, _paint);
        }
        finally
        {
            holder.UnlockCanvasAndPost(canvas);
        }
    }
}
