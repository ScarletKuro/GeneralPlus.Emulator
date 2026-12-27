// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;

namespace GeneralPlus.GhidraCheck;

/// <summary>
/// Records what the emulated CPU does for every opcode, for CompareOpcodes.java to repeat in
/// Ghidra, or exports a small program for CheckCalls.java. Started by scripts/check-ghidra.ps1.
/// </summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        if (args is ["calls", string export])
        {
            CallProgram.Write(export);
            return 0;
        }
        if (args is not [string folder, string set, string group, string part, string parts])
        {
            Console.Error.WriteLine("Usage: GeneralPlus.GhidraCheck FOLDER REGISTER-SET base|extended|edges PART PARTS, or calls FOLDER");
            return 2;
        }

        Directory.CreateDirectory(folder);
        OpcodeRecorder.WriteMemory(Path.Combine(folder, "memory.bin"));
        string path = Path.Combine(folder, "opcodes.txt");
        CpuSetup setup = CpuSetup.All[int.Parse(set, CultureInfo.InvariantCulture)];
        int first = int.Parse(part, CultureInfo.InvariantCulture);
        int step = int.Parse(parts, CultureInfo.InvariantCulture);
        int count = group == "edges"
            ? OpcodeRecorder.WriteEdges(path, setup, first, step)
            : OpcodeRecorder.WriteOpcodes(path, setup, extended: group == "extended", first, step);
        Console.WriteLine($"{count} opcodes");
        return 0;
    }
}
