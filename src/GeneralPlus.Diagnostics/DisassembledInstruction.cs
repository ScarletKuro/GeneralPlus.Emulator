// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics;

public sealed record DisassembledInstruction(uint Address, ushort[] Words, string Text);
