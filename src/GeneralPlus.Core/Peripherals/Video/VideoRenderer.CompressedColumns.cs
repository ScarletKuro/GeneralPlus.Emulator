// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.CompilerServices;

namespace GeneralPlus.Core.Peripherals.Video;

public sealed partial class VideoRenderer
{
    /// <summary>
    /// The columns of a page that the pixels of a horizontally compressed line show, from left to right:
    /// centre + scroll + floor((x + movement - centre) * 128 / scale), wrapped at the page's width. A long
    /// division is carried along instead of dividing for every pixel.
    /// </summary>
    private struct CompressedColumns
    {
        private readonly int _width;
        private readonly int _divisor;
        private readonly int _step;
        private readonly int _remainderStep;
        private int _column;
        private int _remainder;

        /// <param name="x">The first pixel.</param>
        /// <param name="scroll">The page's scroll position.</param>
        /// <param name="movement">How far the line moves before it is scaled.</param>
        /// <param name="scale">The line's width in 128ths, not zero.</param>
        /// <param name="shift">1 where two pixels share a coordinate, or 0.</param>
        /// <param name="width">The page's width.</param>
        public CompressedColumns(int x, int scroll, int movement, int scale, int shift, int width)
        {
            _width = width;
            _divisor = scale << shift;
            (_step, _remainderStep) = Math.DivRem(FullScale, _divisor);
            long position = (x + ((long)(movement - ScaleCentre) << shift)) * FullScale;
            (long column, long remainder) = Math.DivRem(position, _divisor);
            if (remainder < 0)
            {
                remainder += _divisor;
                column--;
            }
            column = (column + ScaleCentre + scroll) % width;
            _column = (int)(column < 0 ? column + width : column);
            _remainder = (int)remainder;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int Next()
        {
            int column = _column;
            int next = column + _step;
            _remainder += _remainderStep;
            if (_remainder >= _divisor)
            {
                _remainder -= _divisor;
                next++;
            }
            _column = next < _width ? next : next % _width;
            return column;
        }
    }
}
