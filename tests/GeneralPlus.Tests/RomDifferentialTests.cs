// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using GeneralPlus.Core.Hardware;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices.Profiles;

static class RomDifferentialTests
{
    public static void Run(
        string[] args,
        bool checkpoint = false,
        bool lifecycle = false,
        bool activity = false,
        bool punirunes = false)
    {
        if (args.Length is < 4 or > 5 || !int.TryParse(args[3], out int frames) || frames <= 0 || frames > 1000000)
        {
            throw new ArgumentException("Usage: --rom-compare ORACLE_EXE BOOT ROM FRAMES [INPUT.csv]");
        }
        if (lifecycle && args.Length != 4)
        {
            throw new ArgumentException("Lifecycle comparison supplies its own setup/wake inputs; omit INPUT.csv.");
        }
        if (activity && (args.Length != 5 || frames < 3600))
        {
            throw new ArgumentException("Activity comparison requires at least 3600 frames and a clock-screen input CSV.");
        }

        string fixture = Path.Combine(Path.GetTempPath(), $"gpl951xx-rom-{Guid.NewGuid():N}.bin");
        string managedSave = fixture + ".managed.sav";
        try
        {
            var start = new ProcessStartInfo(Path.GetFullPath(args[0]));
            start.UseShellExecute = false;
            start.CreateNoWindow = true;
            start.RedirectStandardOutput = true;
            start.RedirectStandardError = true;
            start.ArgumentList.Add(Path.GetFullPath(args[1]));
            start.ArgumentList.Add(Path.GetFullPath(args[2]));
            start.ArgumentList.Add(frames.ToString(System.Globalization.CultureInfo.InvariantCulture));
            start.ArgumentList.Add(fixture);
            if (args.Length == 5)
            {
                start.ArgumentList.Add(Path.GetFullPath(args[4]));
            }
            if (checkpoint)
            {
                string mode = "--checkpoint";
                if (punirunes)
                {
                    mode = "--punirunes";
                }
                else if (activity)
                {
                    mode = "--activity";
                }
                else if (lifecycle)
                {
                    mode = "--lifecycle";
                }
                start.ArgumentList.Add(mode);
            }

            using (Process oracle = Process.Start(start) ?? throw new Exception("Cannot start C++ ROM oracle."))
            {
                Task standardOutput = ForwardOutput(oracle.StandardOutput, Console.Out);
                Task standardError = ForwardOutput(oracle.StandardError, Console.Error);
                oracle.WaitForExit();
                Task.WhenAll(standardOutput, standardError).GetAwaiter().GetResult();
                if (oracle.ExitCode != 0)
                {
                    throw new Exception($"C++ ROM oracle failed with exit code {oracle.ExitCode}.");
                }
            }

            PersistentSession? session = checkpoint ? PersistentSession.Load(args[1], args[2], managedSave) : null;
            var machine = session?.Machine ?? new Gpl951xx(File.ReadAllBytes(args[1]), File.ReadAllBytes(args[2]));
            if (punirunes)
            {
                DeviceProfileCatalog.Default.Resolve([], "punirunes").Release(machine);
            }
            using var reader = new BinaryReader(File.OpenRead(fixture));
            uint expectedMagic = 0x52475031;
            if (activity)
            {
                expectedMagic = 0x52475034;
            }
            else if (lifecycle)
            {
                expectedMagic = 0x52475033;
            }
            else if (checkpoint)
            {
                expectedMagic = 0x52475032;
            }
            if (reader.ReadUInt32() != expectedMagic)
            {
                throw new InvalidDataException("Unrecognized ROM fixture format.");
            }
            uint recordedFrames = reader.ReadUInt32();
            if (recordedFrames == 0 || recordedFrames > frames || (!lifecycle && recordedFrames != frames))
            {
                throw new InvalidDataException("Invalid ROM fixture frame count.");
            }
            frames = (int)recordedFrames;
            uint checkpointFrame = checkpoint ? reader.ReadUInt32() : 0;
            if (checkpoint && (checkpointFrame == 0 || checkpointFrame > frames))
            {
                throw new InvalidDataException("Invalid ROM checkpoint frame.");
            }
            uint lifecycleFlags = 0;
            bool grass = false;
            bool trackingClock = false;
            uint rtcReloads = 0;
            ulong initialTicks = 0;
            ulong initialCycles = 0;
            void ObserveClock(Gpl951xx observed)
            {
                RegisterWriter write = observed.Bus.Registers.WriterOf(0x79f3)!;
                observed.Bus.Registers.MapWrite(0x79f3, (address, oldValue, value) =>
                {
                    if (trackingClock && address == 0x79f3 && (value & 1) != 0 && observed.Bus.Memory[0x79f1] == 0x15)
                    {
                        rtcReloads++;
                    }
                    write(address, oldValue, value);
                });
            }
            if (activity)
            {
                ObserveClock(machine);
            }

            for (int frame = 0; frame < frames; frame++)
            {
                if (activity && frame == 1500)
                {
                    trackingClock = true;
                    initialTicks = machine.Rtc.Ticks;
                    initialCycles = machine.Cycles;
                }
                uint events = reader.ReadUInt32();
                for (int i = 0; i < events; i++)
                {
                    int button = (int)reader.ReadUInt32();
                    bool down = reader.ReadUInt32() != 0;
                    if (punirunes)
                    {
                        DeviceProfileCatalog.Default.Resolve([], "punirunes").SetButton(machine, button, down);
                    }
                    else
                    {
                        machine.SetButton(button, down);
                    }
                }

                machine.RunFrame();
                grass |= activity && machine.Bus.Memory[0x1ed6] == 15 && machine.Bus.Memory[0x1ed7] >= 4;
                TimingDifferentialTests.Snapshot(reader, machine, frame);
                for (int i = 0; i < machine.Pixels.Length; i++)
                {
                    uint expected = reader.ReadUInt32();
                    if (expected != machine.Pixels[i])
                    {
                        throw new Exception($"ROM video divergence at frame {frame}, pixel {i}.");
                    }
                }
                if (lifecycle && frame >= 1500 && IsVisibleGameplay(machine))
                {
                    lifecycleFlags |= 1;
                }
                if (checkpoint && frame + 1 == checkpointFrame)
                {
                    if (lifecycle)
                    {
                        if (!machine.Sleeping || (lifecycleFlags & 1) == 0)
                        {
                            throw new Exception("Managed ROM did not reach gameplay followed by natural standby.");
                        }
                        lifecycleFlags |= 2;
                    }
                    int checkpointLength = (int)reader.ReadUInt32();
                    if (checkpointLength < Gpl951xx.CheckpointHeaderSize || checkpointLength > Gpl951xx.MaximumCheckpointSize)
                    {
                        throw new InvalidDataException("Invalid ROM checkpoint length.");
                    }
                    byte[] nativeCheckpoint = reader.ReadBytes(checkpointLength);
                    session!.SaveSession(1000);
                    if (!machine.CreateCheckpoint().AsSpan().SequenceEqual(nativeCheckpoint))
                    {
                        throw new Exception($"ROM checkpoint bytes diverged at frame {frame}.");
                    }
                    GeneralPlus.Testing.LegacySaveFixture.Write(machine, managedSave, 1000);
                    File.WriteAllBytes(managedSave + ".resume", nativeCheckpoint);
                    session = PersistentSession.Load(args[1], args[2],
                        GeneralPlus.Testing.LegacySaveFixture.Import(args[1], args[2], managedSave));
                    if (!session.RestoreSession())
                    {
                        throw new Exception($"Managed ROM checkpoint restore failed: {session.LastRestoreError}");
                    }
                    machine = session.Machine;
                    if (punirunes)
                    {
                        DeviceProfileCatalog.Default.Resolve([], "punirunes").Release(machine);
                    }
                    if (activity)
                    {
                        ObserveClock(machine);
                    }
                    if (lifecycle)
                    {
                        if (!machine.Sleeping || !machine.CreateCheckpoint().AsSpan().SequenceEqual(nativeCheckpoint))
                        {
                            throw new Exception("Managed sleeping ROM checkpoint did not restore exactly.");
                        }
                        lifecycleFlags |= 4;
                        Console.WriteLine($"Sleeping checkpoint restored at frame {checkpointFrame}.");
                    }
                }
                if ((frame + 1) % 100 == 0)
                {
                    Console.WriteLine($"C# ROM frames: {frame + 1}/{frames}");
                }
            }

            if (lifecycle)
            {
                if (IsVisibleGameplay(machine) && frames == checkpointFrame + 150)
                {
                    lifecycleFlags |= 8;
                }
                if (reader.ReadUInt32() != 15 || lifecycleFlags != 15)
                {
                    throw new Exception("ROM did not complete gameplay, natural standby, restore and visible wake.");
                }
                Console.WriteLine("PASS: natural standby, sleeping restart, 90-frame held-center wake and visible gameplay.");
            }
            if (activity)
            {
                bool nativeGrass = reader.ReadUInt32() != 0;
                uint nativeReloads = reader.ReadUInt32();
                ulong nativeTicks = reader.ReadUInt64();
                ulong nativeCycles = reader.ReadUInt64();
                ulong elapsed = machine.Rtc.Ticks - initialTicks;
                ulong expected = (machine.Cycles - initialCycles) * 32768 / Gpl951xx.TimebaseHz;
                if (!nativeGrass || !grass || rtcReloads != 0 || nativeReloads != 0
                    || nativeTicks != initialTicks || nativeCycles != initialCycles
                    || elapsed < expected || elapsed > expected + 1)
                {
                    throw new Exception("Activity replay failed grass-gathering entry or RTC continuity checks.");
                }
                Console.WriteLine($"PASS: grass gathering with {elapsed / 32768.0:F6} RTC seconds and zero RTC reloads.");
            }

            if ((reader.ReadUInt32() != 0) != machine.Bus.Flash.Dirty)
            {
                throw new Exception("ROM flash dirty flag diverged.");
            }
            int length = (int)reader.ReadUInt32();
            if (length != machine.Bus.Flash.Data.Length || !reader.ReadBytes(length).AsSpan().SequenceEqual(machine.Bus.Flash.Data.Span))
            {
                throw new Exception("ROM final flash contents diverged.");
            }
            if (reader.BaseStream.Position != reader.BaseStream.Length)
            {
                throw new InvalidDataException("Trailing ROM comparison data.");
            }

            int visible = machine.Pixels.Count(pixel => pixel != 0xff000000);
            string resume = checkpoint ? $", with a native-compatible save/restore at frame {checkpointFrame}" : "";
            Console.WriteLine($"PASS: {frames} ROM frames{resume} with exact CPU/memory/RTC/audio/pixels and final flash; "
                + $"{visible} nonblack pixels in the last frame. No user save was loaded or written.");
        }
        finally
        {
            if (File.Exists(fixture))
            {
                File.Delete(fixture);
            }
            foreach (string save in new[] {managedSave, fixture + ".native.sav"})
            {
                foreach (string suffix in new[] {"", ".rtc", ".clock", ".resume", ".tmp"})
                {
                    if (File.Exists(save + suffix))
                    {
                        File.Delete(save + suffix);
                    }
                }
            }
        }
    }

    private static bool IsVisibleGameplay(Gpl951xx machine)
    {
        return !machine.Sleeping && machine.Bus.Memory[0x1ed6] != 0x3c
            && machine.Pixels.Any(pixel => (pixel & 0xffffff) != 0);
    }

    private static async Task ForwardOutput(StreamReader source, TextWriter destination)
    {
        while (await source.ReadLineAsync() is string line)
        {
            await destination.WriteLineAsync(line);
        }
    }
}
