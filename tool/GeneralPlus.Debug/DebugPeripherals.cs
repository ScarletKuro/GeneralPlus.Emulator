// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Hardware;

namespace GeneralPlus.Debug;

/// <summary>The peripherals result: the register window's stored values, the SPI flash state and the RTC.</summary>
public sealed record DebugPeripherals(uint Address, ushort[] RegisterShadows, SpiFlashState Flash, ulong RtcTicks);
