// SPDX-License-Identifier: GPL-2.0-or-later

namespace GeneralPlus.Core.Chips.Gpl162;

/// <summary>One GPIO pin of the chip.</summary>
/// <param name="Port">0 for port A through 3 for port D.</param>
/// <param name="Bit">Bit on the port.</param>
public readonly record struct PortPin(int Port, int Bit);
