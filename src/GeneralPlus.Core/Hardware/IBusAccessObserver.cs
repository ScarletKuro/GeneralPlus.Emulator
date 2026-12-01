// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Hardware;

/// <summary>Observes bus accesses that can have effects beyond plain memory reads.</summary>
internal interface IBusAccessObserver
{
    /// <summary>A write below 0x8000, with the value it replaces.</summary>
    void ObserveWrite(uint address, ushort old, ushort value);

    /// <summary>A read of a hardware register other than palette or sprite RAM.</summary>
    void ObserveRegisterRead(uint address);
}
