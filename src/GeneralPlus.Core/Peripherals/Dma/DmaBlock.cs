// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Peripherals.Dma;

/// <summary>One programmed block of a DMA channel: addresses and remaining words.</summary>
internal readonly record struct DmaBlock(uint Source, uint Destination, uint Length);
