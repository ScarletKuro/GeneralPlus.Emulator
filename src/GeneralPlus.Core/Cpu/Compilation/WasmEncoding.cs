// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu.Compilation;

/// <summary>LEB128 and name encodings of the WebAssembly binary format.</summary>
internal static class WasmEncoding
{
    public static void WriteUnsigned(List<byte> output, ulong value)
    {
        do
        {
            byte low = (byte)(value & 0x7f);
            value >>= 7;
            output.Add(value != 0 ? (byte)(low | 0x80) : low);
        }
        while (value != 0);
    }

    public static void WriteSigned(List<byte> output, long value)
    {
        while (true)
        {
            byte low = (byte)(value & 0x7f);
            value >>= 7;
            bool done = (value == 0 && (low & 0x40) == 0) || (value == -1 && (low & 0x40) != 0);
            output.Add(done ? low : (byte)(low | 0x80));
            if (done)
            {
                return;
            }
        }
    }

    public static void WriteName(List<byte> output, string name)
    {
        byte[] bytes = System.Text.Encoding.UTF8.GetBytes(name);
        WriteUnsigned(output, (ulong)bytes.Length);
        output.AddRange(bytes);
    }
}
