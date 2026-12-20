// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of Machine::session_state and rtc_snapshot in src/machine.cpp.
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Chips.Gpl951xx;

public sealed partial class MemoryBus
{
    internal void ArchiveVideoStorage(SessionArchive archive)
    {
        _paletteBank = archive.U16(_paletteBank);
        _spriteBank = archive.U16(_spriteBank);
        archive.Values(Palette);
        archive.Values(Sprites);
    }

    internal bool ValidSessionBanks()
    {
        return _paletteBank <= 3 && _spriteBank <= 3 && Flash.CaptureState().Address <= Flash.AddressMask;
    }
}
