// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;

static partial class DifferentialTests
{
    private sealed class Bus : CpuBus
    {
        public readonly Dictionary<uint, ushort> Memory = [];
        public uint Hash = 2166136261u;
        public void Mix(uint value)
        {
            Hash = unchecked((Hash ^ value) * 16777619u);
        }
        public override ushort Read(uint address)
        {
            ushort value = Memory.GetValueOrDefault(address, (ushort)(address ^ (address >> 16) ^ 0xa55a));
            Mix(0);
            Mix(address);
            Mix(value);
            return value;
        }
        public override void Write(uint address, ushort value)
        {
            Mix(1);
            Mix(address);
            Mix(value);
            Memory[address] = value;
        }
    }
}
