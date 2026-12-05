// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>One data access of a recorded loop iteration: a RAM read, a register read, or a write.</summary>
/// <param name="Address">Word address accessed.</param>
/// <param name="Write">Whether the access is a write.</param>
internal readonly record struct LoopAccess(uint Address, bool Write);
