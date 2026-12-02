// SPDX-License-Identifier: GPL-2.0-or-later
// Direct ROM clock calls adapted from tools/clock_probe.cpp.
using System.Diagnostics;
using GeneralPlus.Core.Hardware;

internal static class ClockRomTests
{
    public static void Run(string[] arguments)
    {
        if (arguments.Length != 3)
        {
            throw new ArgumentException("Usage: --rom-clock-compare ORACLE_EXE BOOT ROM");
        }
        string fixture = Path.Combine(Path.GetTempPath(), $"gpl951xx-clock-{Guid.NewGuid():N}.bin");
        try
        {
            var start = new ProcessStartInfo(Path.GetFullPath(arguments[0]))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true
            };
            start.ArgumentList.Add(Path.GetFullPath(arguments[1]));
            start.ArgumentList.Add(Path.GetFullPath(arguments[2]));
            start.ArgumentList.Add(fixture);
            start.ArgumentList.Add("--clock-vectors");
            using (Process process = Process.Start(start) ?? throw new Exception("Cannot start ROM clock oracle."))
            {
                string error = process.StandardError.ReadToEnd();
                process.WaitForExit();
                if (process.ExitCode != 0)
                {
                    throw new Exception("ROM clock oracle failed: " + error);
                }
            }
            var machine = new Gpl951xx(File.ReadAllBytes(arguments[1]), File.ReadAllBytes(arguments[2]));
            using var reader = new BinaryReader(File.OpenRead(fixture));
            if (reader.ReadUInt32() != 0x52475043 || reader.ReadUInt32() != 16)
            {
                throw new InvalidDataException("Invalid ROM clock fixture.");
            }
            for (int index = 0; index < 16; index++)
            {
                uint kind = reader.ReadUInt32();
                ulong value = reader.ReadUInt64();
                ulong halfseconds = reader.ReadUInt64();
                if (kind == 0)
                {
                    ulong ticks = value * 32768;
                    for (int part = 0; part < 6; part++)
                    {
                        machine.Bus.Write(0x79f1, (ushort)(0x10 + part));
                        machine.Bus.Write(0x79f2, (byte)(ticks >> (part * 8)));
                        machine.Bus.Write(0x79f3, 1);
                    }
                }
                else if (kind == 1)
                {
                    machine.Bus.Memory[0x400] = 0;
                    machine.Bus.Memory[0x401] = 17;
                    machine.Bus.Memory[0x402] = (ushort)value;
                    machine.Bus.Memory[0x403] = 1424;
                    machine.Bus.Memory[0x404] = 0;
                    Invoke(machine, 0xf5d6);
                }
                else
                {
                    throw new InvalidDataException("Unknown ROM clock vector.");
                }
                Invoke(machine, 0xf6d5);
                ushort[] expected =
                [
                    (ushort)(halfseconds % 120),
                    (ushort)(halfseconds / 120 % 60),
                    (ushort)(halfseconds / 7200 % 24),
                    (ushort)(halfseconds / 172800),
                    (ushort)((halfseconds / 172800) >> 16)
                ];
                if (!machine.Bus.Memory.AsSpan(0x400, 5).SequenceEqual(expected))
                {
                    throw new Exception($"Managed ROM calendar conversion failed vector {index}.");
                }
                TimingDifferentialTests.Snapshot(reader, machine, index);
                foreach (uint pixel in machine.Pixels)
                {
                    if (reader.ReadUInt32() != pixel)
                    {
                        throw new Exception("ROM clock framebuffer state diverged.");
                    }
                }
            }
            if (reader.BaseStream.Position != reader.BaseStream.Length)
            {
                throw new InvalidDataException("Trailing ROM clock fixture data.");
            }
            Console.WriteLine("PASS: 16 ROM calendar conversion/set/read vectors with exact C++ CPU/memory/RTC state.");
        }
        finally
        {
            File.Delete(fixture);
        }
    }

    private static void Invoke(Gpl951xx machine, ushort entry)
    {
        machine.Cpu.Reset();
        machine.Cpu.State.FirMove = 0;
        machine.Cpu.State.DivisionBit = 0;
        machine.Cpu.State.Registers[0] = 0x27fc;
        machine.Bus.Memory[0x27fd] = 0;
        machine.Bus.Memory[0x27fe] = 0x400;
        machine.Bus.Memory[0x27ff] = 0;
        machine.Bus.Memory[0x100] = 0xf040;
        machine.Bus.Memory[0x101] = entry;
        machine.Cpu.SetProgramCounter(0x100);
        int steps = 0;
        while (machine.Cpu.ProgramCounter != 0x102 && steps++ < 1000000)
        {
            machine.Cpu.Step();
        }
        if (machine.Cpu.ProgramCounter != 0x102)
        {
            throw new Exception("Managed ROM clock conversion did not return.");
        }
    }
}
