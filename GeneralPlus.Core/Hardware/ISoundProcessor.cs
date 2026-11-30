// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Hardware;

/// <summary>Register and sample-clock connection for a sound engine.</summary>
public interface ISoundProcessor
{
    short LeftSample { get; }
    short RightSample { get; }
    void Reset();
    void Tick();
    ushort ReadRegister(uint offset);
    ushort ReadPhaseRegister(uint offset);
    ushort ReadControl(uint offset);
    void WriteRegister(uint offset, ushort value);
    void WritePhaseRegister(uint offset, ushort value);
    void WriteControl(uint offset, ushort value);
}
