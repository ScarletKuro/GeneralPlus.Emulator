// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>
/// The memory the CPU reads and writes beyond the RAM and code it maps
/// directly: hardware registers, video windows and anything unmapped.
/// </summary>
/// <remarks>
/// The machine's <see cref="Hardware.MemoryBus"/> derives from it; CPU tests
/// supply plain word arrays or recording buses. An abstract class rather than
/// an interface or delegates: under WebAssembly a virtual call is the cheapest
/// of the three.
/// </remarks>
public abstract class CpuBus
{
    /// <summary>Reads a 16-bit word, applying any read side effects of the addressed device.</summary>
    /// <param name="address">22-bit word address.</param>
    /// <returns>The word at <paramref name="address"/>.</returns>
    public abstract ushort Read(uint address);

    /// <summary>Writes a 16-bit word, applying any write side effects of the addressed device.</summary>
    /// <param name="address">22-bit word address.</param>
    /// <param name="value">Word to write.</param>
    public abstract void Write(uint address, ushort value);
}
