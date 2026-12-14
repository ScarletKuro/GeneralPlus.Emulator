// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics.CodeAnalysis;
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
        CheckSlowProducer(type);
    }

    private static void CheckSlowProducer(Type type)
    {
        Exception? failure = null;
        Action frame = () => Thread.Sleep(80);
        using var loop = (IDisposable)Activator.CreateInstance(type, frame,
            (Action<Exception>)(error => failure = error))!;
        var start = type.GetMethod("Start")!.CreateDelegate<Action<bool>>(loop);
        var pause = type.GetMethod("SetPaused")!.CreateDelegate<Action<bool>>(loop);
        var rate = type.GetProperty("FramesPerSecond")!;
        double ReadRate() => (double)rate.GetValue(loop)!;

        start(false);
        Expect(SpinWait.SpinUntil(() => ReadRate() > 0, 3000),
            "The producer measures completed frames against wall time.");
        double measured = ReadRate();
        Expect(measured > 0 && measured < 20 && failure is null,
            "A slow producer reports its actual speed instead of the nominal 30 FPS.");
        pause(true);
        Expect(ReadRate() == 0, "Pause resets the speed measurement.");
        Console.WriteLine("PASS: actual emulation speed and pause measurement checks.");
    }

    private static void Expect([DoesNotReturnIf(false)] bool condition, string message)
    {
        if (!condition)
        {
            throw new Exception(message);
        }
    }
}
