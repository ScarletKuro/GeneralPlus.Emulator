// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Code;

/// <summary>What an export wrote.</summary>
/// <param name="Instructions">Instructions that ran.</param>
/// <param name="Functions">Addresses calls and interrupts entered.</param>
/// <param name="Overlays">Pieces of code that ran but were replaced before the end.</param>
public sealed record CodeExportSummary(int Instructions, int Functions, int Overlays);
