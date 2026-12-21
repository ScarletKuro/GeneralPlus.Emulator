// SPDX-License-Identifier: BSD-3-Clause
// State adapted from src/audio.hpp. Copyright Ryan Holtz, Jonathan Gevaryahu.
// IMA state copyright Andrew Gardner, Aaron Giles. BSD terms: THIRD_PARTY_NOTICES.md.
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Peripherals.Sound;

public sealed partial class ImaAdpcm
{
    internal void Archive(SessionArchive archive)
    {
        Signal = archive.I32(Signal);
        Step = archive.I32(Step);
        LoopSignal = archive.I32(LoopSignal);
        LoopStep = archive.I32(LoopStep);
        Saved = archive.Boolean(Saved);
    }

    /// <summary>Whether the restored step indices lie within the step table.</summary>
    internal bool ValidState()
    {
        return Step is >= 0 and <= 88 && LoopStep is >= 0 and <= 88;
    }
}
