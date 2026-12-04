// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Hardware;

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

    /// <summary>Read a channel register in the 0x7c00-0x7dff bank.</summary>
    /// <param name="offset">Word offset from 0x7c00.</param>
    ushort ReadRegister(uint offset);

    /// <summary>Read a channel phase register in the 0x7e00-0x7fff bank.</summary>
    /// <param name="offset">Word offset from 0x7e00.</param>
    ushort ReadPhaseRegister(uint offset);

    /// <summary>Read a global control register in the 0x7b80-0x7b9f bank.</summary>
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
