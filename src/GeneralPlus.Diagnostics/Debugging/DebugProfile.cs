// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Debugging;

/// <summary>Where the CPU spent a stepped run: its busiest code and hardware registers.</summary>
/// <param name="Stop">How the run ended: the frame count, or a breakpoint or watchpoint first.</param>
/// <param name="Frames">Frames the run completed.</param>
/// <param name="Instructions">Instructions the CPU executed; stepping runs each literally, without loop fast-forward.</param>
/// <param name="Regions">The busiest 64-word code regions by instructions executed, busiest first.</param>
/// <param name="Addresses">The most executed instruction addresses, busiest first.</param>
/// <param name="Registers">The most accessed hardware registers (0x7000-0x7fff), busiest first.</param>
public sealed record DebugProfile(DebugStop Stop, ulong Frames, long Instructions, DebugCount[] Regions,
    DebugCount[] Addresses, DebugAccessCount[] Registers);
