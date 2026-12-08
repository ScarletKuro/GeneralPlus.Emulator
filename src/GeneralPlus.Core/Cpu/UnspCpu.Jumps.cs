// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of src/cpu/cpu.cpp (MAME u'nSP interpreter).
// Copyright Segher Boessenkool, Ryan Holtz, David Haywood.
// See LICENSE and THIRD_PARTY_NOTICES.md at the repository root.
namespace GeneralPlus.Core.Cpu;

// Conditional jumps: the condition by flag state tables.
public sealed partial class UnspCpu
{
    // Condition (opcode bits 15..12) by flag state (SR bits 9..6: N Z S C).
    private static readonly bool[] JumpConditions = CreateJumpConditionTable();
    private static readonly uint[] ConditionFlags = CreateConditionFlags();

    /// <summary>Whether a conditional jump is taken, by condition (opcode bits 15..12) and flag state (SR bits 9..6).</summary>
    internal static bool JumpTaken(int condition, int flags)
    {
        return JumpConditions[(condition << 4) | flags];
    }

    /// <summary>The SR flag bits whose value can decide a conditional jump's condition.</summary>
    internal static uint JumpConditionFlags(int condition)
    {
        return ConditionFlags[condition & 15];
    }

    private static uint[] CreateConditionFlags()
    {
        var read = new uint[16];
        for (int condition = 0; condition < 16; condition++)
        {
            for (uint sr = 0; sr < 16u << CarryShift; sr += 1u << CarryShift)
            {
                foreach (uint flag in (ReadOnlySpan<uint>)[Carry, Zero, Sign, Negative])
                {
                    if (JumpCondition(condition, sr) != JumpCondition(condition, sr ^ flag))
                    {
                        read[condition] |= flag;
                    }
                }
            }
        }
        return read;
    }

    private static bool[] CreateJumpConditionTable()
    {
        var table = new bool[256];
        for (int condition = 0; condition < 16; condition++)
        {
            for (int flags = 0; flags < 16; flags++)
            {
                uint sr = (uint)flags << CarryShift;
                table[(condition << 4) | flags] = JumpCondition(condition, sr);
            }
        }
        return table;
    }

    private static bool JumpCondition(int condition, uint flags)
    {
        bool carry = (flags & Carry) != 0;
        bool zero = (flags & Zero) != 0;
        bool sign = (flags & Sign) != 0;
        bool negative = (flags & Negative) != 0;
        return condition switch
        {
            0 => !carry,
            1 => carry,
            2 => !sign,
            3 => sign,
            4 => !zero,
            5 => zero,
            6 => !negative,
            7 => negative,
            8 => zero || !carry,
            9 => !zero && carry,
            10 => zero || sign,
            11 => !zero && !sign,
            12 => negative == sign,
            13 => negative != sign,
            14 => true,
            _ => false
        };
    }
}
