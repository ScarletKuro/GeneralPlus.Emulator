// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Peripherals.Sound;

namespace GeneralPlus.Core.Tests.Chips.Gpl951;

public sealed partial class TimingTests
{
    private sealed class TestSound : ISoundProcessor
    {
        private ushort _register;
        public int Ticks { get; private set; }
        public short LeftSample { get; private set; }
        public short RightSample { get; private set; }
        public Action<bool>? IdleChanged { get; set; }

        public void Reset()
        {
            Ticks = 0;
            LeftSample = 0;
            RightSample = 0;
            _register = 0;
        }

        public void Tick()
        {
            Ticks++;
            LeftSample = 10000;
            RightSample = -10000;
        }

        public int TicksSafeToBatch(int limit, bool statusObserved, StableWordReader read)
        {
            // Ticks read no memory and leave the register unchanged.
            return limit;
        }

        public ushort ReadRegister(uint offset)
        {
            return _register;
        }

        public ushort ReadPhaseRegister(uint offset)
        {
            return _register;
        }

        public ushort ReadControl(uint offset)
        {
            return _register;
        }

        public void WriteRegister(uint offset, ushort value)
        {
            _register = value;
        }

        public void WritePhaseRegister(uint offset, ushort value)
        {
            _register = value;
        }

        public void WriteControl(uint offset, ushort value)
        {
            _register = value;
        }
    }
}
