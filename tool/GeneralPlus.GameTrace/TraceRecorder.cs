// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using GeneralPlus.Core.Hardware;
using GeneralPlus.Core.Storage;
using GeneralPlus.Desktop;

namespace GeneralPlus.GameTrace;

/// <summary>
/// Runs a game with a fixed input script and fingerprints RAM, the frame
/// buffer, the audio stream and machine time after every emulated second.
/// Identical fingerprints show two builds emulate identically.
/// </summary>
internal static class TraceRecorder
{
    private const int FramesPerSecond = 30;

    public static IEnumerable<TraceSecond> Record(TraceOptions options)
    {
        byte[] game = File.ReadAllBytes(options.Rom);
        byte[] boot = options.Boot is null ? [] : File.ReadAllBytes(options.Boot);
        BootMode mode = options.Boot is null ? BootMode.Independent : BootMode.ReferenceRom;
        var catalog = DeviceProfileCatalog.LoadDirectory(Path.Combine(AppContext.BaseDirectory, "profiles"));
        HandheldControls controls = catalog.Resolve(game, "auto");
        // Profiles match the dump; the machine boots from the decoded image.
        var machine = new Gpl951xx(boot, SpiImageEncoding.Normalize(game), bootMode: mode);
        // As the desktop does: construction resets the machine, then the
        // profile wires the board before the first instruction runs.
        controls.ConfigureHardware(machine);

        using var audio = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var stopwatch = new Stopwatch();
        for (int second = 0; second < options.Seconds; second++)
        {
            stopwatch.Restart();
            for (int frame = 0; frame < FramesPerSecond; frame++)
            {
                PressScriptedButtons(machine, controls, second * FramesPerSecond + frame);
                machine.RunFrame();
                audio.AppendData(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(machine.Audio)));
            }
            long host = stopwatch.ElapsedMilliseconds;
            yield return new TraceSecond(second, StateHash(machine), Hex(audio.GetCurrentHash()),
                machine.Instructions, machine.Cycles, host);
        }
    }

    /// <summary>Press the profile's second button every three seconds and its first every 1.5 seconds.</summary>
    private static void PressScriptedButtons(Gpl951xx machine, HandheldControls controls, int frame)
    {
        if (controls.ButtonCount > 1)
        {
            controls.SetButton(machine, 1, frame % 90 < 4);
        }
        if (controls.ButtonCount > 0)
        {
            controls.SetButton(machine, 0, frame % 45 >= 20 && frame % 45 < 24);
        }
    }

    private static string StateHash(Gpl951xx machine)
    {
        using var state = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        state.AppendData(MemoryMarshal.AsBytes(machine.Bus.Memory.AsSpan(0, 0x8000)));
        state.AppendData(MemoryMarshal.AsBytes(machine.Pixels.AsSpan()));
        return Hex(state.GetCurrentHash());
    }

    private static string Hex(byte[] hash)
    {
        return Convert.ToHexString(hash, 0, 8);
    }
}
