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

    /// <summary>Reset the engine's registers when the machine resets.</summary>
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
    /// Read a global control register in the 0x7b80-0x7b9f bank. The channel
    /// status (offset 0x0f) has no read side effects, and once zero it stays
    /// zero until a register is written: channels stop on their own, but only
    /// a write starts one.
    /// </summary>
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
