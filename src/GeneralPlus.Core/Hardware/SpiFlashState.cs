// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of src/machine.cpp; GPL951xx reference copyright David Haywood.

namespace GeneralPlus.Core.Hardware;

/// <summary>The serial flash command state, independent of the SoC receive FIFO.</summary>
public readonly record struct SpiFlashState(
    byte Command,
    uint Position,
    uint Address,
    bool WriteEnabled,
    byte Status,
    byte Configuration,
    bool Dirty);
