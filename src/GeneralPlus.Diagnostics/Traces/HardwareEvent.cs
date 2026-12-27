// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json.Serialization;
using GeneralPlus.Core.Peripherals.Dma;

namespace GeneralPlus.Diagnostics.Traces;

/// <summary>One recorded access to memory or a hardware register.</summary>
/// <param name="Cycles">Machine master ticks at the access.</param>
/// <param name="ProgramCounter">The accessing instruction's address, when known.</param>
/// <param name="Address">Word address accessed.</param>
/// <param name="Value">Value read or written.</param>
/// <param name="Write">Whether the access is a write.</param>
/// <param name="Dma">The DMA transfer that made the access; null for the CPU's own.</param>
public sealed record HardwareEvent(ulong Cycles, uint? ProgramCounter, uint Address, ushort Value, bool Write,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DmaAccess? Dma = null);
