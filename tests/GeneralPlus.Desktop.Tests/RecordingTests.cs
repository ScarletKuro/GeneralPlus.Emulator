// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.Reflection;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Diagnostics;
using GeneralPlus.Diagnostics.Scenarios;
using GeneralPlus.Diagnostics.Traces;

namespace GeneralPlus.Desktop.Tests;

internal static class RecordingTests
{
    public static void Run()
    {
        string directory = Path.Combine(Path.GetTempPath(), "generalplus-recording-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            byte[] game = new byte[0x100000];
            "GP-SPIF-HEADER--0123456789abcdef"u8.CopyTo(game);
            BinaryPrimitives.WriteUInt32LittleEndian(game.AsSpan(0x7c), 0x9040);
            BinaryPrimitives.WriteUInt16LittleEndian(game.AsSpan(0x80), 0xee41);
            string rom = Path.Combine(directory, "synthetic.bin");
            File.WriteAllBytes(rom, game);
            foreach (string profile in new[] { "chiikawa", "punirunes", "monster-ball", "monster-ball-mecha-nage", "kenshi-no-michi", "sumikko-gacha", "sumikko-catch" })
            {
                Check(directory, rom, profile);
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
        Console.WriteLine("PASS: desktop recording and headless replay agree for buttons, finger, microphone, motion, sword, rotary and selectors.");
    }

    private static void Check(string directory, string rom, string profile)
    {
        Assembly desktop = Assembly.Load("GeneralPlus.Desktop");
        Type optionsType = desktop.GetType("GeneralPlus.Desktop.DesktopOptions", true)!;
        object options = optionsType.GetMethod("Parse")!.Invoke(null, [new[] { "--rom", rom, "--no-save", "--controls", profile }])!;
        Type windowType = desktop.GetType("GeneralPlus.Desktop.EmulatorWindow", true)!;
        using var window = (Form)Activator.CreateInstance(windowType, options)!;
        const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
        windowType.GetField("_session", members)!.SetValue(window, PersistentSession.LoadIndependent(rom));
        void Call(string name, params object[] values) => windowType.GetMethod(name, members)!.Invoke(window, values);
        Call("ConfigureControls");
        string recording = Path.Combine(directory, profile + ".json");
        // Accessory setup chosen before recording must survive its start and replay.
        switch (profile)
        {
            case "kenshi-no-michi":
                Call("SelectSword", 3);
                break;
            case "sumikko-catch":
                Call("SelectAccessory", 1);
                break;
        }
        Call("StartRecording", recording);
        var deviceInputs = (DeviceInputs)windowType.GetField("_deviceInputs", members)!.GetValue(window)!;
        if ((profile == "kenshi-no-michi" && deviceInputs.Sword!.Sword != 3)
            || (profile == "sumikko-catch" && deviceInputs.SelectedAccessory != 1))
        {
            throw new Exception(profile + ": starting a recording reset the accessory setup.");
        }
        Call("SetInput", 0, 1, true);
        switch (profile)
        {
            case "punirunes":
                Call("SetInput", 3, 1, true);
                Call("SetDirection", 2, 1, true);
                break;
            case "monster-ball":
                Call("SetMicrophoneInput", 1, true);
                break;
            case "monster-ball-mecha-nage":
                Call("SetDirection", 0, 1, true);
                Call("StartMotionGesture", false);
                break;
            case "kenshi-no-michi":
                Call("SelectSword", 2);
                Call("SetSwordDepth", 8);
                break;
            case "sumikko-gacha":
                Call("TurnRotary", 4, 120);
                Call("TurnRotary", 4, 120);
                break;
            case "sumikko-catch":
                Call("SelectAccessory", 2);
                Call("SetDirection", 3, 1, true);
                break;
        }
        int heldFrames = profile == "sumikko-catch" ? 12 : 2;
        for (int frame = 0; frame < heldFrames; frame++)
        {
            Call("RunEmulationFrame");
        }
        Call("ReleaseInputs");
        Call("RunEmulationFrame");
        Call("RunEmulationFrame");
        Call("StopRecording");
        var loaded = new DiagnosticSession(rom, null, recording + ".sav", profile);
        var inputs = new DeviceInputs(loaded.Session.Machine, loaded.Controls);
        ReplayScenario scenario = ScenarioFile.Read(recording, loaded.Controls);
        var playback = new ScenarioPlayback(scenario, inputs);
        for (int frame = 0; frame < scenario.Frames; frame++)
        {
            playback.BeforeFrame(frame);
            loaded.Session.Machine.RunFrame();
        }
        FrameFingerprint final = FrameFingerprint.Capture(loaded.Session.Machine, scenario.Frames);
        foreach (ScenarioAssertion assertion in scenario.Assertions)
        {
            string? failure = AssertionEvaluator.Check(assertion, loaded.Session.Machine, final, loaded.Resumed);
            if (failure is not null)
            {
                throw new Exception(profile + ": " + failure);
            }
        }
        string originalHash = TraceMetadata.HashFile(recording + ".sav");
        object replayOptions = optionsType.GetMethod("Parse")!.Invoke(null, [new[] { "--rom", rom, "--input", recording }])!;
        if ((string)optionsType.GetProperty("OfflineTime")!.GetValue(replayOptions)! != "keep")
        {
            throw new Exception("Recorded desktop playback must keep its initial clock without a time-away dialog.");
        }
        using var replayWindow = (Form)Activator.CreateInstance(windowType, replayOptions)!;
        PersistentSession replaySession = PersistentSession.LoadIndependent(rom, recording + ".sav");
        if (!replaySession.RestoreSession())
        {
            throw new Exception("Recorded initial save could not be restored.");
        }
        windowType.GetField("_session", members)!.SetValue(replayWindow, replaySession);
        windowType.GetField("_restored", members)!.SetValue(replayWindow, true);
        void ReplayCall(string name) => windowType.GetMethod(name, members)!.Invoke(replayWindow, null);
        ReplayCall("ConfigureControls");
        ReplayCall("PrepareReplay");
        for (int frame = 0; frame < scenario.Frames; frame++)
        {
            ReplayCall("RunEmulationFrame");
        }
        ReplayCall("SaveSession");
        if (originalHash != TraceMetadata.HashFile(recording + ".sav"))
        {
            throw new Exception("Desktop playback changed a recording's initial save.");
        }
        if (final != FrameFingerprint.Capture(replaySession.Machine, scenario.Frames))
        {
            throw new Exception(profile + ": desktop playback diverged from headless playback.");
        }
    }
}
