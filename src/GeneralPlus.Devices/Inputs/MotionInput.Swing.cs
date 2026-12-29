// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices;

public sealed partial class MotionInput
{
    /// <summary>A position that travels to its target at a fixed speed, as a hand moves a device.</summary>
    private struct Swing(int position, int unitsPerSecond)
    {
        private int _from = position;
        private ulong _since;

        public int Target { get; private set; } = position;

        public void MoveTo(int target, ulong cycles, ulong cyclesPerSecond)
        {
            _from = At(cycles, cyclesPerSecond);
            _since = cycles;
            Target = target;
        }

        // A machine time before the start, as after a reset, counts as arrived.
        public readonly int At(ulong cycles, ulong cyclesPerSecond)
        {
            int distance = Math.Abs(Target - _from);
            ulong elapsed = cycles >= _since ? cycles - _since : ulong.MaxValue;
            if (distance == 0 || elapsed >= cyclesPerSecond)
            {
                return Target;
            }
            int travelled = (int)Math.Min((ulong)distance, elapsed * (ulong)unitsPerSecond / cyclesPerSecond);
            return _from + (Math.Sign(Target - _from) * travelled);
        }
    }
}
