// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;

namespace GeneralPlus.InternalRomCheck;

/// <summary>
/// Plays scenarios on two machines, one with a dump of the chip's internal ROM and one with the
/// model's services in its place, and compares their notes, recorded voices and pictures.
/// </summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        string? pictures = null;
        if (args is [.. string[] before, "--pictures", string folder])
        {
            pictures = folder;
            args = before;
        }
        if (args is not [string rom, string dump, _, ..])
        {
            Console.Error.WriteLine("Usage: GeneralPlus.InternalRomCheck ROM INTERNAL-ROM SCENARIO... [--pictures FOLDER]");
            return 2;
        }

        byte[] bytes = File.ReadAllBytes(dump);
        var words = new ushort[bytes.Length / 2];
        for (int word = 0; word < words.Length; word++)
        {
            words[word] = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(2 * word));
        }
        bool same = true;
        foreach (string script in args[2..])
        {
            string? output = pictures is null ? null : Directory.CreateDirectory(Path.Combine(pictures, Path.GetFileNameWithoutExtension(script))).FullName;
            Task<Recording> reference = Task.Run(() => Recording.Play(rom, script, words, output));
            Recording model = Recording.Play(rom, script, internalRom: null, output);
            Console.WriteLine($"{Path.GetFileNameWithoutExtension(script)}:");
            same &= Comparison.Print(reference.GetAwaiter().GetResult(), model);
        }
        return same ? 0 : 1;
    }
}
