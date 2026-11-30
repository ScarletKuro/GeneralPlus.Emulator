// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of src/cpu/cpu.cpp (MAME u'nSP interpreter).
// Copyright Segher Boessenkool, Ryan Holtz, David Haywood.
// See LICENSE and THIRD_PARTY_NOTICES.md at the repository root.

namespace GeneralPlus.Core.Cpu;

public sealed partial class UnspCpu
{
    // The standalone C++ reference also retains this predicate without callers.
    private bool op_is_divq(ushort op)
    {
        return (op & 0xf163) == 0xf163;
    }
}
