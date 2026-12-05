// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using GeneralPlus.Core.Hardware;

namespace GeneralPlus.Diagnostics.Traces;

public sealed record FrameFingerprint(int Frame, string Machine, string Flash, string Video, string Audio,
    uint ProgramCounter, ulong Instructions, ulong Cycles, ulong RtcTicks, bool Sleeping)
{
    public static FrameFingerprint Capture(Gpl951xx machine, int frame, byte[]? state = null)
    {
        return new(frame, Hash(state ?? machine.CreateDiagnosticState()), Hash(machine.Bus.Flash.Data.Span),
            Hash(MemoryMarshal.AsBytes(machine.Pixels.AsSpan())), Hash(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(machine.Audio))),
            machine.Cpu.ProgramCounter, machine.Instructions, machine.Cycles, machine.Rtc.Ticks, machine.Sleeping);
    }

    public static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}
