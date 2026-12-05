// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Hardware;

/// <summary>
/// Reads a memory word without side effects, when its contents cannot change
/// over a stretch of time the caller is about to skip.
/// </summary>
/// <param name="address">Word address as the sound processor fetches it.</param>
/// <param name="value">The word, when it is stable.</param>
/// <returns>False when the word may change meanwhile, or is read through state that may.</returns>
public delegate bool StableWordReader(uint address, out ushort value);
