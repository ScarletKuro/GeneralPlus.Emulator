// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Hardware;

/// <summary>Observes the bus accesses of a recorded loop iteration.</summary>
internal interface IBusAccessObserver
{
    /// <summary>A write below 0x8000, with the value it replaces.</summary>
    void ObserveWrite(uint address, ushort old, ushort value);

    /// <summary>A read of a hardware register other than palette or sprite RAM.</summary>
    void ObserveRegisterRead(uint address);

    /// <summary>A read of RAM below 0x7000 through the bus; the CPU reads RAM directly unless that is suspended.</summary>
    void ObserveRamRead(uint address);
}
