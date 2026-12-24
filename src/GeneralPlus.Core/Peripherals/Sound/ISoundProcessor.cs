// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Peripherals.Sound;

/// <summary>Register and sample-clock connection for a sound engine.</summary>
public interface ISoundProcessor
{
    /// <summary>Left output sample produced by the most recent <see cref="Tick"/>; the machine adds it to the DAC output.</summary>
    short LeftSample { get; }

    /// <summary>Right output sample produced by the most recent <see cref="Tick"/>; the machine adds it to the DAC output.</summary>
    short RightSample { get; }

    /// <summary>Return the engine to its power-on state when the machine resets.</summary>
    void Reset();

    /// <summary>Advance the engine by one 48 kHz output sample period.</summary>
    void Tick();

    /// <summary>
    /// How many of the following <see cref="Tick"/> calls can run late, in one
    /// batch after the CPU has executed past them, with identical results,
    /// provided no sound register is written meanwhile: every memory word the
    /// engine reads during them is stable, and, when the CPU observes it, the
    /// channel status register (control offset 0x0f) does not change. Loop
    /// fast-forward skips CPU time only within this bound. Returning fewer
    /// than the true number is always correct; 0 limits skips to the next tick.
    /// </summary>
    /// <param name="limit">The most ticks of interest.</param>
    /// <param name="statusObserved">Whether the CPU reads the channel status meanwhile.</param>
    /// <param name="read">Side-effect-free access to memory words that cannot change meanwhile.</param>
    /// <returns>A tick count from 0 to <paramref name="limit"/>.</returns>
    int TicksSafeToBatch(int limit, bool statusObserved, StableWordReader read);

    /// <summary>Read a channel register in the 0x7c00-0x7dff bank.</summary>
    /// <param name="offset">Word offset from 0x7c00.</param>
    ushort ReadRegister(uint offset);

    /// <summary>Read a channel phase register in the 0x7e00-0x7fff bank.</summary>
    /// <param name="offset">Word offset from 0x7e00.</param>
    ushort ReadPhaseRegister(uint offset);

    /// <summary>
    /// Told whether the channel status register (control offset 0x0f) reads zero:
    /// on reset, and before anything can read it after it may have become zero or
    /// nonzero, whoever caused that. While idle is reported, compiled code takes the
    /// status as zero without reading it; an engine that never reports is always read.
    /// Time alone must not start a channel. The machine sets this; other callers must leave it.
    /// </summary>
    Action<bool>? IdleChanged { get; set; }

    /// <summary>Read a global control register in the 0x7b80-0x7b9f bank; reading the channel status (offset 0x0f) has no side effects.</summary>
    /// <param name="offset">Word offset from 0x7b80.</param>
    ushort ReadControl(uint offset);

    /// <summary>Apply a firmware write to a channel register in the 0x7c00-0x7dff bank.</summary>
    /// <param name="offset">Word offset from 0x7c00.</param>
    /// <param name="value">Word written by the firmware.</param>
    void WriteRegister(uint offset, ushort value);

    /// <summary>Apply a firmware write to a channel phase register in the 0x7e00-0x7fff bank.</summary>
    /// <param name="offset">Word offset from 0x7e00.</param>
    /// <param name="value">Word written by the firmware.</param>
    void WritePhaseRegister(uint offset, ushort value);

    /// <summary>Apply a firmware write to a global control register in the 0x7b80-0x7b9f bank.</summary>
    /// <param name="offset">Word offset from 0x7b80.</param>
    /// <param name="value">Word written by the firmware.</param>
    void WriteControl(uint offset, ushort value);
}
