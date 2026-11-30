// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;

internal static partial class IndependentBootRomTests
{
    private static PersistentSession Standby(PersistentSession session, string game, string save)
    {
        for (int idle = 0; idle < 3600 && !session.Machine.Sleeping; idle++)
        {
            session.Machine.RunFrame();
            Progress(session.Machine);
        }
        if (!session.Machine.Sleeping)
        {
            throw new Exception("Independent ROM did not enter natural standby after gameplay.");
        }
        ulong sleepingFrame = session.Machine.Frames;
        session = RoundTrip(session, game, save);
        if (!session.Machine.Sleeping)
        {
            throw new Exception("Independent sleeping checkpoint restarted awake.");
        }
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
        if (session.Machine.Sleeping || session.Machine.Bus.Memory[0x1ed6] == 0x3c
            || !session.Machine.Pixels.Any(pixel => pixel != 0xff000000))
        {
            throw new Exception("Independent sleeping restart did not return to visible gameplay.");
        }
        Console.WriteLine($"PASS: independent natural standby at frame {sleepingFrame}, "
            + "exact sleeping restore and held-center wake.");
        return session;
    }
}
