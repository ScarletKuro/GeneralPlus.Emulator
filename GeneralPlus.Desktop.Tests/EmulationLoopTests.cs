// SPDX-License-Identifier: GPL-2.0-or-later
using System.Reflection;

namespace GeneralPlus.Desktop.Tests;

internal static class EmulationLoopTests
{
    public static void Run()
    {
        int frames = 0;
        int producerThread = 0;
        Exception? failure = null;
        Type type = Assembly.Load("GeneralPlus.Desktop").GetType("GeneralPlus.Desktop.EmulationLoop", true)!;
        Action frame = () =>
        {
            producerThread = Environment.CurrentManagedThreadId;
            Interlocked.Increment(ref frames);
        };
        using var loop = (IDisposable)Activator.CreateInstance(type, frame, (Action<Exception>)(error => failure = error))!;
        var start = type.GetMethod("Start")!.CreateDelegate<Action<bool>>(loop);
        var pause = type.GetMethod("SetPaused")!.CreateDelegate<Action<bool>>(loop);
        start(false);
        Expect(SpinWait.SpinUntil(() => Volatile.Read(ref frames) >= 3, 2000), "The producer starts independently.");
        int before = Volatile.Read(ref frames);
        // Model a native dropdown or other blocking operation on the UI thread.
        Thread.Sleep(200);
        Expect(Volatile.Read(ref frames) >= before + 4
            && producerThread != Environment.CurrentManagedThreadId,
            "Blocking the caller/UI thread does not stop frame and audio production.");
        pause(true);
        before = Volatile.Read(ref frames);
        Thread.Sleep(80);
        Expect(Volatile.Read(ref frames) == before, "Pause waits for in-flight work and suspends the producer.");
        pause(false);
        Expect(SpinWait.SpinUntil(() => Volatile.Read(ref frames) > before, 2000), "Resume restarts the producer.");
        loop.Dispose();
        before = Volatile.Read(ref frames);
        Thread.Sleep(40);
        Expect(Volatile.Read(ref frames) == before && failure is null,
            "Disposal joins the producer before audio/session resources are released.");
        Console.WriteLine("PASS: independent production, UI stalls, pause/resume and shutdown checks.");
    }

    private static void Expect(bool condition, string message)
    {
        if (!condition)
        {
            throw new Exception(message);
        }
    }
}
