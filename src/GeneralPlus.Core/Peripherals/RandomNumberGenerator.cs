// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Peripherals;

/// <summary>
/// P_Random0 and P_Random1: a pseudo-random word on each read of either
/// register. The hardware's sequence is unknown; this one repeats after each reset.
/// </summary>
internal sealed class RandomNumberGenerator(uint seed)
{
    /// <summary>P_Random0; P_Random1 follows it.</summary>
    internal const uint FirstRegister = 0x70e0;
    internal const uint LastRegister = 0x70e1;

    private readonly uint _seed = seed;
    private uint _state = seed;

    internal static bool IsRegister(uint address) => address is >= FirstRegister and <= LastRegister;

    internal void Map(RegisterMap map) => map.MapRead(FirstRegister, LastRegister, _ => Next());

    internal void Reset() => _state = _seed;

    internal void Archive(SessionArchive archive) => _state = archive.U32(_state);

    /// <summary>Bit 15 is always clear: firmware uses the word as a signed number.</summary>
    private ushort Next()
    {
        _state ^= _state << 13;
        _state ^= _state >> 17;
        _state ^= _state << 5;
        return (ushort)(_state & 0x7fff);
    }
}
