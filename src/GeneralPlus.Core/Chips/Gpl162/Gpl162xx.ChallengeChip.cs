// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.External;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Chips.Gpl162;

// A chip on the board that firmware questions before it goes on.
public sealed partial class Gpl162xx
{
    private ChallengeChip? _challenge;
    private PortPin _challengeData;
    private PortPin _challengeClock;
    private PortPin _challengeModeLow;
    private PortPin _challengeModeHigh;

    /// <summary>Wires the chip firmware questions, whose level wins on the data pin while it answers.</summary>
    /// <param name="data">The data pin, which both sides drive.</param>
    /// <param name="clock">The clock pin.</param>
    /// <param name="modeLow">The lower mode pin.</param>
    /// <param name="modeHigh">The higher mode pin.</param>
    public void ConnectChallengeChip(PortPin data, PortPin clock, PortPin modeLow, PortPin modeHigh)
    {
        CheckPin(data, nameof(data));
        CheckPin(clock, nameof(clock));
        CheckPin(modeLow, nameof(modeLow));
        CheckPin(modeHigh, nameof(modeHigh));
        _challenge = new ChallengeChip();
        _challengeData = data;
        _challengeClock = clock;
        _challengeModeLow = modeLow;
        _challengeModeHigh = modeHigh;
        UpdateChallengeChip();
    }

    private void UpdateChallengeChip()
    {
        _challenge?.Update(IsDrivenHigh(_challengeClock),
            (IsDrivenHigh(_challengeModeLow) ? 1 : 0) | (IsDrivenHigh(_challengeModeHigh) ? 2 : 0), IsDrivenHigh(_challengeData));
    }

    private bool IsDrivenHigh(PortPin pin) => ((DrivenHigh(pin.Port) >> pin.Bit) & 1) != 0;

    /// <summary>Only boards with the chip record it; the board identity tells them apart.</summary>
    private void ArchiveChallengeChip(SessionArchive archive) => _challenge?.Archive(archive);
}
