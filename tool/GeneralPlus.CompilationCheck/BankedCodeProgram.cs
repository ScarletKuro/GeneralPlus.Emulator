// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.CompilationCheck;

/// <summary>
/// Firmware that switches the banked window between two routines at the same
/// address, both entered from one block outside it: generated code must
/// continue into the routine of the bank shown, not the one compiled first.
/// </summary>
internal static class BankedCodeProgram
{
    private const string Name = "routines at one address in two banks";
    private const int Frames = 5;
    private const int RomSize = 8 * 1024 * 1024;
    private const uint Total = 0x100;
    private const int Caller = 0xf000;
    // Where the ROM holds what address 0x310100 shows in banks 0 and 1.
    private static readonly int[] Routines = [0xf0100, 0x2f0100];

    /// <summary>Returns 0 when compiled and interpreted execution match, 2 otherwise.</summary>
    public static int Run(BlockCompiler compiler)
    {
        byte[] image = CreateImage();
        var compiled = new Gpl162xx(image, CartridgeFormat.Rom);
        var interpreted = new Gpl162xx(image, CartridgeFormat.Rom);
        compiled.Cpu.BlockCompiler = compiler;
        try
        {
            for (int frame = 1; frame <= Frames; frame++)
            {
                compiled.RunFrame();
                interpreted.RunFrame();
                if (!compiled.CreateCheckpoint().AsSpan().SequenceEqual(interpreted.CreateCheckpoint()))
                {
                    Console.WriteLine($"{Name}: compiled execution differs at frame {frame} (total {compiled.Peek(Total):x}/{interpreted.Peek(Total):x})");
                    return 2;
                }
            }
            // The caller and a routine in each bank.
            if (compiled.Cpu.CompiledBlocks < 3)
            {
                Console.WriteLine($"{Name}: only {compiled.Cpu.CompiledBlocks} blocks were compiled");
                return 2;
            }
            Console.WriteLine($"{Name}: {Frames} frames match ({compiled.Cpu.CompiledBlocks} blocks compiled, {compiled.Instructions} instructions)");
            return 0;
        }
        finally
        {
            compiled.Cpu.BlockCompiler = null;
        }
    }

    private static byte[] CreateImage()
    {
        var image = new byte[RomSize];
        Load(0xfff7, [Caller]);
        Load(Caller,
        [
            0x9443,         // r2 = 3
            0xfeb1, 0x0100, // goto 0x310100
        ]);
        for (int bank = 0; bank < Routines.Length; bank++)
        {
            Load(Routines[bank],
            [
                0x9311, (ushort)Total,      // r1 = [Total]
                (ushort)(0x0241 + bank),    // r1 += 1 in bank 0, 2 in bank 1
                0xd311, (ushort)Total,      // [Total] = r1
                0x970b, (ushort)(1 - bank), // r3 = the other bank
                0xd713, 0x7810,             // [bank switch] = r3
                0xfe80, Caller,             // goto Caller
            ]);
        }
        return image;

        void Load(int address, ReadOnlySpan<ushort> words)
        {
            foreach (ushort word in words)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2 * address++), word);
            }
        }
    }
}
