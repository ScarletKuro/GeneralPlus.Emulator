// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>
/// The memory the CPU reads and writes beyond the RAM and code it maps
/// directly: hardware registers, video windows and anything unmapped.
/// </summary>
/// <remarks>
/// The machine's <see cref="Hardware.MemoryBus"/> implements it; CPU tests
/// supply plain word arrays or recording buses.
/// </remarks>
public interface ICpuBus
{
    ushort Read(uint address);

    void Write(uint address, ushort value);
}
