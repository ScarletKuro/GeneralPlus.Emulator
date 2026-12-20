// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of Machine::session_state and rtc_snapshot in src/machine.cpp.
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Chips.Gpl951xx;

public sealed partial class SpiController
{
    internal void ArchiveReceiveFifo(SessionArchive archive)
    {
        archive.Queue(_receiveFifo, 32);
    }
}
