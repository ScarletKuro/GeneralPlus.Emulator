// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics.CodeAnalysis;
using GeneralPlus.Core.Cpu;

namespace GeneralPlus.Core.Machine;

/// <summary>One host update at 30 Hz. Execution and bus dispatch remain chip-local.</summary>
public interface IMachine : IInputPins
{
    /// <summary>Advance the chip and publish its latest video and stereo samples.</summary>
    void RunFrame();

    /// <summary>
    /// Executes one instruction and every peripheral event it reaches, exactly as
    /// <see cref="RunFrame"/> would without its shortcuts; completing a frame publishes it.
    /// </summary>
    void StepInstruction();

    /// <summary>Restart firmware while retaining persistent devices.</summary>
    void Reset();

    /// <summary>Completed host updates since reset.</summary>
    ulong Frames { get; }

    /// <summary>The CPU, for diagnostics and for installing a compiler.</summary>
    UnspCpu Cpu { get; }

    /// <summary>Machine time since reset, in ticks of the chip's fixed clock.</summary>
    ulong Cycles { get; }

    /// <summary>Guest instructions executed since reset.</summary>
    ulong Instructions { get; }

    /// <summary>Those of <see cref="Instructions"/> that loop fast-forward accounted instead of executing.</summary>
    ulong SkippedLoopInstructions { get; }

    /// <summary>The loops recorded for fast-forward since reset, with a fingerprint of the evidence they gave its analysis.</summary>
    LoopRecordingStatistics LoopRecordings { get; }

    /// <summary>Whether firmware has powered the chip down until a key or clock wakes it.</summary>
    bool Sleeping { get; }

    /// <summary>Whether the CPU is stopped until an interrupt while the chip keeps running.</summary>
    bool Waiting { get; }

    /// <summary>Width of the visible frame.</summary>
    int PixelWidth { get; }

    /// <summary>Height of the visible frame.</summary>
    int PixelHeight { get; }

    /// <summary>Reusable ARGB frame buffer, borrowed until the next update.</summary>
    uint[] Pixels { get; }

    /// <summary>Draws the current display contents into <see cref="Pixels"/>, as at the end of a frame.</summary>
    void Render();

    /// <summary>Interleaved stereo PCM (<see cref="PcmFormat"/>), empty for silent machines.</summary>
    List<short> Audio { get; }

    /// <summary>
    /// The word the CPU sees at an address, read without side effects or advancing
    /// time. Hardware registers give their stored words, not what a read returns.
    /// </summary>
    ushort Peek(uint address);

    /// <summary>
    /// The word the CPU would fetch as an instruction from an address: as <see cref="Peek"/>, except
    /// where the CPU still has the words of code that has since gone from memory.
    /// </summary>
    ushort PeekInstruction(uint address) => Peek(address);

    /// <summary>
    /// The host's identity for the board wiring this machine runs on. Checkpoints
    /// record it, and a restore sets it to the recorded value, so a host can tell
    /// whether a checkpoint came from the same board; zero when unknown. The
    /// emulator gives it no meaning.
    /// </summary>
    ulong BoardIdentity { get; set; }

    /// <summary>Serializes the running machine, bound to its ROM and current persistent storage.</summary>
    byte[] CreateCheckpoint();

    /// <summary>
    /// Resumes a checkpoint made with the same ROM and persistent storage; on
    /// failure the previous state is kept.
    /// </summary>
    /// <param name="file">What <see cref="CreateCheckpoint"/> returned.</param>
    /// <param name="error">Why the checkpoint was rejected, or null on success.</param>
    /// <returns>True when the checkpoint was restored.</returns>
    bool TryRestoreCheckpoint(ReadOnlySpan<byte> file, [NotNullWhen(false)] out string? error);

    /// <summary>
    /// Serializes machine state and host inputs for comparison: equal states
    /// continue identically. Not a save format; persistent storage and frame
    /// outputs are compared separately.
    /// </summary>
    byte[] CreateDiagnosticState();
}
