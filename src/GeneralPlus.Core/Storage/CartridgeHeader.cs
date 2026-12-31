// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips;

namespace GeneralPlus.Core.Storage;

/// <summary>What a cartridge's boot header shows: the chip whose boot ROM reads it and the storage it is in.</summary>
public readonly record struct CartridgeHeader(ChipFamily Family, CartridgeFormat Format);
