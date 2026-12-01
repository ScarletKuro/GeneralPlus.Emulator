// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Hardware;
using GeneralPlus.Core.Storage;
using GeneralPlus.Testing;

static class PersistenceTests
{
    private static int _checks;

    public static void Run()
    {
        using var directory = new PersistenceTestDirectory();
        string bootPath = Path.Combine(directory.Path, "boot.bin");
        string gamePath = Path.Combine(directory.Path, "game.bin");
        string savePath = Path.Combine(directory.Path, "managed.sav");
        var boot = new byte[8192];
        boot[0] = 0x41;
        boot[1] = 0xee;
        boot[^1] = 0x80;
        var game = new byte[SpiFlash.Capacity];
        Array.Fill(game, (byte)255);
        File.WriteAllBytes(bootPath, boot);
        File.WriteAllBytes(gamePath, game);
        File.WriteAllText(savePath + ".tmp", "keep existing temp file");

        PersistentSession session = PersistentSession.Load(bootPath, gamePath, savePath);
        Expect(session.OfflineSeconds(1000) is null, "New saves never guess an offline interval.");
        ProgramFlash(session.Machine, 0x123, 0x42);
        session.Machine.Bus.Write(0x123, 0x5678);
        session.Machine.Cpu.State.Registers[1] = 0x1234;
        session.Machine.Cpu.State.ShiftBuffer = 3;
        session.Machine.Cpu.State.IrqShiftBuffer = 5;
        session.Machine.Cpu.State.FiqShiftBuffer = 7;
        session.Machine.Bus.Write(0x786f, 0x0e);
        session.Machine.Bus.Write(0x78a7, 0x0e00);
        session.Machine.SetButton(1, true);
        session.Machine.RunFrame();
        session.SaveSession(1000);
        byte[] checkpoint = session.Machine.CreateCheckpoint();
        Expect(new FileInfo(savePath).Length < SpiFlash.Capacity
            && !File.Exists(savePath + ".rtc") && !File.Exists(savePath + ".clock") && !File.Exists(savePath + ".resume"),
            "Flash differences, RTC, host timestamp and native checkpoint share one compact container.");
        Expect(!session.Machine.Bus.Flash.Dirty, "Successful flash persistence clears dirty state.");
        Expect(File.ReadAllText(savePath + ".tmp") == "keep existing temp file",
            "Atomic writes do not truncate a pre-existing fixed-name temporary file.");
        Expect(File.ReadAllBytes(gamePath).AsSpan().SequenceEqual(game), "Source ROM remains unchanged by flash writes.");

        PersistentSession resumed = PersistentSession.Load(bootPath, gamePath, savePath);
        Expect(resumed.Machine.Frames == 0, "Loading files does not silently restore a running checkpoint.");
        Expect(resumed.OfflineSeconds(1000 + 25 * 3600) == 25 * 3600UL,
            "Offline intervals survive process-style reload across midnight.");
        Expect(resumed.OfflineSeconds(900) == 0, "A backwards host clock never rewinds game time.");
        Expect(resumed.RestoreSession() && resumed.LastRestoreError is null, "A separate machine restores the running checkpoint.");
        Expect(resumed.Machine.CreateCheckpoint().AsSpan().SequenceEqual(checkpoint), "Checkpoint round trip preserves every serialized byte.");
        Expect(resumed.Machine.Buttons.All(value => value == 0xffff) && resumed.Machine.Audio.Count == 0,
            "Successful restore releases host keys and clears buffered audio.");
        Expect(resumed.Machine.Bus.Read(0x123) == 0x5678 && resumed.Machine.Cpu.State.Registers[1] == 0x1234
            && resumed.Machine.Cpu.State.IrqShiftBuffer == 5 && resumed.Machine.Cpu.State.FiqShiftBuffer == 7,
            "Running restore preserves RAM, CPU registers and all interrupt shift contexts.");

        session.Machine.SetButton(1, false);
        session.Machine.RunFrame();
        resumed.Machine.RunFrame();
        Expect(session.Machine.CreateCheckpoint().AsSpan().SequenceEqual(resumed.Machine.CreateCheckpoint())
            && session.Machine.Audio.SequenceEqual(resumed.Machine.Audio), "Restored execution continues deterministically.");
        Expect(resumed.OfflineSeconds(2000) is null, "RTC changes invalidate an already-used timestamp anchor.");
        resumed.Machine.Bus.Write(0x780d, 0x500a);
        resumed.SaveSession(2000);
        PersistentSession sleeping = PersistentSession.Load(bootPath, gamePath, savePath);
        Expect(sleeping.RestoreSession() && sleeping.Machine.Sleeping, "Sleeping checkpoints survive a process-style restart.");
        sleeping.Machine.SetButton(1, true);
        Expect(!sleeping.Machine.Sleeping, "Restored standby wakes from an enabled GPIO edge.");
        CorruptionTests(sleeping.Machine);

        var bootlessPayload = new Gpl951xx(boot, game);
        bootlessPayload.RunFrame();
        Array.Clear(bootlessPayload.Bus.Memory, 0x8000, 4096);
        var referenceDestination = new Gpl951xx(boot, game);
        Expect(referenceDestination.TryRestoreCheckpoint(bootlessPayload.CreateCheckpoint(), out _)
            && referenceDestination.Bus.Read(0x8000) == 0xee41,
            "A native checkpoint with an empty boot region preserves the destination BIOS.");
        referenceDestination.Reset();
        Expect(referenceDestination.Cpu.ProgramCounter == 0x8000,
            "Cold boot after restoring a BIOS-free payload retains the reference reset vector.");

        LegacySaveFixture.Write(resumed.Machine, savePath, 2000);
        byte[] clock = File.ReadAllBytes(savePath + ".clock");
        clock[24] ^= 1;
        File.WriteAllBytes(savePath + ".clock", clock);
        PersistentSession badClock = PersistentSession.Load(bootPath, gamePath, savePath);
        Expect(badClock.ClockWarning is not null && badClock.OfflineSeconds(3000) is null,
            "Corrupt timestamp metadata does not prevent loading flash or invent an offline interval.");
        File.Delete(savePath + ".clock");
        Expect(PersistentSession.Load(bootPath, gamePath, savePath).OfflineSeconds(3000) is null,
            "Legacy saves without timestamp metadata remain loadable.");

        PersistentSession disabled = PersistentSession.Load(bootPath, gamePath);
        int filesBefore = Directory.GetFiles(directory.Path).Length;
        ProgramFlash(disabled.Machine, 0x123, 0x21);
        disabled.SaveSession(1000);
        Expect(disabled.Machine.Bus.Flash.Dirty && Directory.GetFiles(directory.Path).Length == filesBefore,
            "No-save sessions perform no persistent writes.");
        ExpectThrows<ArgumentException>(() => PersistentSession.Load(bootPath, gamePath, gamePath),
            "Save destinations cannot replace source ROMs.");
        File.WriteAllBytes(savePath, [1]);
        ExpectThrows<InvalidDataException>(() => PersistentSession.Load(bootPath, gamePath, savePath),
            "Truncated flash saves are rejected.");
        File.WriteAllBytes(savePath, game);
        File.WriteAllBytes(savePath + ".rtc", [1]);
        ExpectThrows<InvalidDataException>(() => PersistentSession.Load(bootPath, gamePath, savePath),
            "Truncated RTC saves are rejected.");
        Expect(File.ReadAllBytes(bootPath).AsSpan().SequenceEqual(boot) && File.ReadAllBytes(gamePath).AsSpan().SequenceEqual(game),
            "Persistence tests leave source boot and game images unchanged.");

        string blocked = Path.Combine(directory.Path, "blocked.sav");
        Directory.CreateDirectory(blocked);
        try
        {
            PersistentSession failing = PersistentSession.Load(bootPath, gamePath, blocked);
            ProgramFlash(failing.Machine, 0x100, 0x42);
            filesBefore = Directory.GetFiles(directory.Path).Length;
            bool writeFailed = false;
            try
            {
                failing.SaveSession(1000);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                writeFailed = true;
            }
            Expect(writeFailed, "A failed atomic replacement reports its write failure.");
            Expect(failing.Machine.Bus.Flash.Dirty && Directory.GetFiles(directory.Path).Length == filesBefore,
                "Failed flash writes retain dirty state, clean up their temp file and do not write a checkpoint.");
        }
        finally
        {
            Directory.Delete(blocked);
        }
        Console.WriteLine($"PASS: {_checks} managed persistence/checkpoint regression checks.");
    }

    private static void CorruptionTests(Gpl951xx machine)
    {
        byte[] original = machine.CreateCheckpoint();
        ushort[] buttons = (ushort[])machine.Buttons.Clone();
        short[] audio = machine.Audio.ToArray();
        void Reject(byte[] data, string reason, string? expectedError = null)
        {
            bool restored = machine.TryRestoreCheckpoint(data, out string? error);
            Expect(!restored && error is not null && (expectedError is null || error.Contains(expectedError)), reason);
            Expect(machine.CreateCheckpoint().AsSpan().SequenceEqual(original)
                && machine.Buttons.SequenceEqual(buttons) && machine.Audio.SequenceEqual(audio),
                reason + " leaves complete running state intact.");
        }

        Reject([], "Empty checkpoints reject");
        Reject(new byte[Gpl951xx.MaximumCheckpointSize + 1], "Oversized checkpoints reject");
        byte[] changed = (byte[])original.Clone();
        changed[0] ^= 1;
        Reject(changed, "Invalid checkpoint magic rejects");
        changed = (byte[])original.Clone();
        changed[8] = 99;
        Reject(changed, "Unknown checkpoint versions reject");
        changed = (byte[])original.Clone();
        changed[12] ^= 1;
        Reject(changed, "Mismatched ROM identity rejects");
        changed = (byte[])original.Clone();
        changed[20] ^= 1;
        Reject(changed, "Mismatched flash identity rejects");
        changed = (byte[])original.Clone();
        changed[28] ^= 1;
        Reject(changed, "Incorrect checkpoint length rejects");
        changed = (byte[])original.Clone();
        changed[^1] ^= 1;
        Reject(changed, "Damaged payload checksum rejects");

        // Version 5 starts with a sensor-presence flag and display geometry,
        // then CPU fields, memory, pixels, RTC, ADC, five counters and sleeping.
        const int sleepingOffset = 44 + 10 + 162 + 0x9000 * 2 + 128 * 128 * 4 + 256 + 6 * 2 + 5 * 8;
        changed = (byte[])original.Clone();
        changed[sleepingOffset] = 2;
        Seal(changed);
        Reject(changed, "Noncanonical boolean rejects after partial state import", "boolean");
        changed = (byte[])original.Clone();
        BinaryPrimitives.WriteUInt64LittleEndian(changed.AsSpan(sleepingOffset + 17), 0);
        Seal(changed);
        Reject(changed, "Invalid next-frame timing rejects after complete state import", "hardware");
        changed = (byte[])original.Clone();
        const int firstDacCount = sleepingOffset + 33 + 8 * 8 + 3 * 8 + 2 * 2;
        BinaryPrimitives.WriteUInt32LittleEndian(changed.AsSpan(firstDacCount), 17);
        Seal(changed);
        Reject(changed, "Oversized DAC FIFO rejects", "FIFO");
        const int soundStateBytes = 5378;
        const int timingStateBytes = 33;
        int soundStart = original.Length - timingStateBytes - 8 - soundStateBytes;
        changed = (byte[])original.Clone();
        BinaryPrimitives.WriteUInt64LittleEndian(changed.AsSpan(soundStart), 0x7ff8000000000000);
        Seal(changed);
        Reject(changed, "Nonfinite sound clock rejects", "audio");
        changed = (byte[])original.Clone();
        BinaryPrimitives.WriteUInt16LittleEndian(changed.AsSpan(soundStart - 4096 * 4 - 4), 4);
        Seal(changed);
        Reject(changed, "Invalid video bank rejects after complete state import", "hardware");
    }

    private static void Seal(byte[] checkpoint)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(checkpoint.AsSpan(36), PersistenceHash.Compute(checkpoint.AsSpan(44)));
    }

    private static void ProgramFlash(Gpl951xx machine, uint address, byte value)
    {
        machine.Bus.Write(0x7b42, 0x1000);
        machine.Bus.Write(0x7b48, 0);
        machine.Bus.Write(0x7b41, 6);
        machine.Bus.Write(0x7b42, 0);
        machine.Bus.Write(0x7b43, (ushort)address);
        machine.Bus.Write(0x7b44, (ushort)(address >> 16));
        machine.Bus.Write(0x7b41, 2);
        machine.Bus.Write(0x7b45, value);
    }

    private static void Expect(bool condition, string message)
    {
        _checks++;
        if (!condition)
        {
            throw new Exception(message);
        }
    }

    private static void ExpectThrows<T>(Action action, string message) where T : Exception
    {
        try
        {
            action();
        }
        catch (T)
        {
            _checks++;
            return;
        }
        throw new Exception(message);
    }
}
