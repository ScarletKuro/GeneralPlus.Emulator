// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Diagnostics.Traces;

/// <summary>SHA-256 hashes and counters that identify the machine after a frame; equal fingerprints mean equal emulation.</summary>
/// <param name="Frame">Completed frames.</param>
/// <param name="Machine">Hash of the full diagnostic machine state.</param>
/// <param name="Flash">Hash of the persistent storage: SPI flash, or a GPL162xx board's serial EEPROM.</param>
/// <param name="Video">Hash of the frame buffer.</param>
/// <param name="Audio">Hash of the frame's PCM samples.</param>
/// <param name="ProgramCounter">The PC after the frame.</param>
/// <param name="Instructions">Instructions executed in total.</param>
/// <param name="Cycles">Master ticks run in total.</param>
/// <param name="RtcTicks">Real-time clock ticks; zero without that clock.</param>
/// <param name="Sleeping">Whether the CPU sleeps.</param>
public sealed record FrameFingerprint(int Frame, string Machine, string Flash, string Video, string Audio,
    uint ProgramCounter, ulong Instructions, ulong Cycles, ulong RtcTicks, bool Sleeping)
{
    /// <summary>Fingerprints the machine after <paramref name="frame"/> completed frames; <paramref name="state"/> reuses a diagnostic state already captured.</summary>
    public static FrameFingerprint Capture(IMachine machine, int frame, byte[]? state = null)
    {
        return new(frame, Hash(state ?? machine.CreateDiagnosticState()), Hash(MachineInspector.Storage(machine)),
            Hash(MemoryMarshal.AsBytes(machine.Pixels.AsSpan())), Hash(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(machine.Audio))),
            machine.Cpu.ProgramCounter, machine.Instructions, machine.Cycles, MachineInspector.RtcTicks(machine), machine.Sleeping);
    }

    /// <summary>Uppercase hexadecimal SHA-256 of <paramref name="bytes"/>.</summary>
    public static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}
