// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>A recorded loop iteration's request for one byte of a clock that runs while the loop does.</summary>
/// <param name="Access">Index of the requesting write in the iteration's access list.</param>
/// <param name="Data">The register that then holds the byte.</param>
/// <param name="Shift">The byte's position in the clock's count, in bits.</param>
/// <param name="Offset">CPU cycles from the start of the iteration to the request.</param>
internal readonly record struct LoopClockRead(int Access, uint Data, int Shift, long Offset);
