// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;
using GeneralPlus.Diagnostics;

namespace GeneralPlus.Debug;

/// <summary>The state result: machine time, CPU state, inputs and the debugger's break- and watchpoints.</summary>
public sealed record DebugMachineState(ulong Frames, ulong Cycles, ulong Instructions, bool Sleeping, bool Waiting,
    uint ProgramCounter, CpuState Cpu, ulong RtcTicks, ushort[] Buttons, ushort[] Adc, short MicrophoneSample,
    uint[] Breakpoints, MemoryWatchpoint[] Watchpoints);
