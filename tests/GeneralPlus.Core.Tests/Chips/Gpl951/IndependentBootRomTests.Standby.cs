// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl951;

public sealed partial class IndependentBootRomTests
{
    private static void Standby(PersistentSession session, string game, string save)
    {
        for (int idle = 0; idle < 3600 && !session.Machine.Sleeping; idle++)
        {
            session.Machine.RunFrame();
        }
        Assert.True(session.Machine.Sleeping, "Independent ROM did not enter natural standby after gameplay.");
        session = RoundTrip(session, game, save);
        Assert.True(session.Machine.Sleeping, "Independent sleeping checkpoint restarted awake.");
        session.Machine.SetButton(1, true);
        for (int held = 0; held < 90; held++)
        {
            session.Machine.RunFrame();
        }
        session.Machine.SetButton(1, false);
        for (int settled = 0; settled < 60; settled++)
        {
            session.Machine.RunFrame();
        }
        Assert.False(session.Machine.Sleeping);
        Assert.NotEqual(0x3c, session.Machine.Bus.Memory[0x1ed6]);
        Assert.Contains(session.Machine.Pixels, pixel => pixel != 0xff000000);
    }
}
