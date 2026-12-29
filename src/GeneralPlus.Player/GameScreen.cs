// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using GeneralPlus.Hosting;

namespace GeneralPlus.Player;

/// <summary>The machine's picture, as large as fits with its shape kept and its pixels sharp.</summary>
internal sealed partial class GameScreen : Control, IVideoOutput
{
    private readonly Lock _gate = new();
    private uint[] _pixels = [];
    private PixelSize _size;
    private bool _updating;
    // Interface thread only.
    private WriteableBitmap? _picture;

    public GameScreen()
    {
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
    }

    /// <summary>Show a frame; called on the emulation thread. A frame the interface is too busy for is skipped.</summary>
    public void Present(ReadOnlySpan<uint> pixels, int width, int height)
    {
        lock (_gate)
        {
            if (_pixels.Length != pixels.Length)
            {
                _pixels = new uint[pixels.Length];
            }
            pixels.CopyTo(_pixels);
            _size = new PixelSize(width, height);
            if (_updating)
            {
                return;
            }
            _updating = true;
        }
        Dispatcher.UIThread.Post(UpdatePicture, DispatcherPriority.Render);
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        // The bars beside the picture take the pointer as well.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        if (_picture is { } picture)
        {
            context.DrawImage(picture, new Rect(picture.Size), PictureBounds(picture.PixelSize));
        }
    }

    private void UpdatePicture()
    {
        lock (_gate)
        {
            _updating = false;
            if (_picture?.PixelSize != _size)
            {
                _picture?.Dispose();
                // The machine's ARGB words are BGRA bytes in memory.
                _picture = new WriteableBitmap(_size, new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
            }
            using ILockedFramebuffer target = _picture.Lock();
            for (int row = 0; row < _size.Height; row++)
            {
                MemoryMarshal.AsBytes(_pixels.AsSpan(row * _size.Width, _size.Width))
                    .CopyTo(Row(target, row));
            }
        }
        InvalidateVisual();
    }

    private static unsafe Span<byte> Row(ILockedFramebuffer target, int row)
    {
        return new Span<byte>((byte*)target.Address + (row * target.RowBytes), target.RowBytes);
    }

    // Centred, with edges on whole device pixels so that they stay sharp.
    private Rect PictureBounds(PixelSize picture)
    {
        double scale = Math.Min(Bounds.Width / picture.Width, Bounds.Height / picture.Height);
        double pixels = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        double width = Math.Round(picture.Width * scale * pixels) / pixels;
        double height = Math.Round(picture.Height * scale * pixels) / pixels;
        double left = Math.Round((Bounds.Width - width) / 2 * pixels) / pixels;
        double top = Math.Round((Bounds.Height - height) / 2 * pixels) / pixels;
        return new Rect(left, top, width, height);
    }
}
