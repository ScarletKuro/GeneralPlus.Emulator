// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices;

public sealed partial class MotionInput
{
    // The hand that moves the device: it holds it in the middle, at a side or in a corner,
    // each coordinate from -1 to 1, right and up positive.
    private struct Hand
    {
        private int _fromX;
        private int _fromY;
        private int _x;
        private int _y;
        private ulong _since;

        // Directions that change at the same moment belong to one movement.
        public void MoveTo(int x, int y, ulong cycles)
        {
            if (cycles != _since)
            {
                (_fromX, _fromY) = (_x, _y);
                _since = cycles;
            }
            (_x, _y) = (x, y);
        }

        // A movement speeds up towards where it goes and then slows down again. Held at a
        // side, the hand is turning around there, which pulls towards the middle.
        public readonly (int X, int Y) AccelerationAt(ulong cycles, ulong cyclesPerSecond)
        {
            ulong elapsed = cycles >= _since ? cycles - _since : ulong.MaxValue;
            ulong half = cyclesPerSecond / 15;
            (int X, int Y) towards = (Math.Sign(_x - _fromX), Math.Sign(_y - _fromY));
            if (elapsed < half)
            {
                return towards;
            }
            bool middle = _x == 0 && _y == 0;
            return middle && elapsed < half * 2 ? (-towards.X, -towards.Y) : (-_x, -_y);
        }
    }
}
