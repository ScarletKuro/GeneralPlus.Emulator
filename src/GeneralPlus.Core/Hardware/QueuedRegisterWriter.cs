// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu.Compilation;

namespace GeneralPlus.Core.Hardware;

/// <summary>
/// Applies the effects of writes to one register, in order. Each word is
/// already stored; an effect depends only on its write's values, including
/// the captured word, and changes nothing the CPU can read.
/// </summary>
public delegate void QueuedRegisterWriter(ReadOnlySpan<QueuedWrite> writes);
