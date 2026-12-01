// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Desktop;

internal sealed record FlashProfile
{
    public byte ManufacturerId { get; init; } = 0xc2;
    public byte MemoryType { get; init; } = 0x20;
}
