// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace GeneralPlus.Desktop.Tests;

/// <summary>The desktop handle's speed counts only time spent turning, as the browser handle does.</summary>
internal static class RotaryTurnTimerTests
{
    public static void Run()
    {
        Type type = Assembly.Load("GeneralPlus.Desktop").GetType("GeneralPlus.Desktop.RotaryTurnTimer", true)!;

        // A slow, steady turn: 10 ms mouse events and one step every 100 ms, as the
        // dial reports each step when it happens.
        object timer = Activator.CreateInstance(type, nonPublic: true)!;
        Invoke(timer, "Start", 0.0);
        for (int tick = 1; tick <= 100; tick++)
        {
            Invoke(timer, "Moved", tick / 100.0, true);
            if (tick % 10 == 0)
            {
                Expect(Speed(timer, 1) == 10, "A steady slow turn keeps its speed of 10 transitions per second.");
            }
        }

        // Holding still for ten seconds, then turning quickly, must not stretch the turn.
        Invoke(timer, "Start", 0.0);
        Invoke(timer, "Moved", 10.0, false);
        for (int tick = 1; tick <= 10; tick++)
        {
            Invoke(timer, "Moved", 10.0 + tick / 100.0, true);
        }
        Expect(Speed(timer, 12) == 120, "A turn after holding still keeps the mouse's speed.");

        // The first event after a pause counts at most 50 ms, and one movement at most 250 ms.
        Invoke(timer, "Start", 0.0);
        Invoke(timer, "Moved", 10.0, true);
        Expect(Speed(timer, 12) == 240, "A single event after holding still counts at most 50 ms of turning.");
        Invoke(timer, "Start", 0.0);
        for (int tick = 1; tick <= 100; tick++)
        {
            Invoke(timer, "Moved", tick / 10.0, true);
        }
        Expect(Speed(timer, 1) == 4, "One movement takes at most a quarter second.");
        Console.WriteLine("PASS: desktop handle speed counts only time spent turning.");
    }

    private static void Invoke(object timer, string method, params object[] arguments)
    {
        timer.GetType().GetMethod(method)!.Invoke(timer, arguments);
    }

    private static int Speed(object timer, int steps)
    {
        return (int)timer.GetType().GetMethod("Speed")!.Invoke(timer, [steps])!;
    }

    private static void Expect([DoesNotReturnIf(false)] bool condition, string message)
    {
        if (!condition)
        {
            throw new Exception(message);
        }
    }
}
