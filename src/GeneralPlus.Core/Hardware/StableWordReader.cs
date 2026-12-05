// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Hardware;

/// <summary>
/// Reads a word of sample memory without side effects, when its contents
/// cannot change while the CPU makes no bus writes.
/// </summary>
/// <param name="address">Word address as the sound processor fetches it.</param>
/// <param name="value">The word, when it is stable.</param>
/// <returns>False when the word may change (RAM, registers) or depends on state the CPU may change.</returns>
public delegate bool StableWordReader(uint address, out ushort value);
