// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace GeneralPlus.Diagnostics;

/// <summary>Writes the machine's ARGB frame buffer as an 8-bit RGB PNG.</summary>
public static class PngWriter
{
    private static readonly byte[] Signature = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0d, 0x0a, 0x1a, 0x0a];
    private static readonly uint[] CrcTable = CreateCrcTable();

    /// <summary>Writes <paramref name="pixels"/>, row by row from the top, to a new or replaced file at <paramref name="path"/>.</summary>
    /// <param name="path">The PNG file to write.</param>
    /// <param name="pixels">ARGB pixels; the alpha byte is ignored.</param>
    /// <param name="width">Image width in pixels.</param>
    /// <param name="height">Image height in pixels.</param>
    public static void Write(string path, uint[] pixels, int width, int height)
    {
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
        {
            var row = new byte[1 + (width * 3)];
            for (int y = 0; y < height; y++)
            {
                // Each row starts with filter type 0: none.
                for (int x = 0; x < width; x++)
                {
                    uint pixel = pixels[(y * width) + x];
                    row[1 + (x * 3)] = (byte)(pixel >> 16);
                    row[2 + (x * 3)] = (byte)(pixel >> 8);
                    row[3 + (x * 3)] = (byte)pixel;
                }
                zlib.Write(row);
            }
        }

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        // Bit depth 8, colour type 2 (RGB), default compression, filter and interlace.
        header[8] = 8;
        header[9] = 2;

        using FileStream file = File.Create(path);
        file.Write(Signature);
        WriteChunk(file, "IHDR", header);
        WriteChunk(file, "IDAT", compressed.ToArray());
        WriteChunk(file, "IEND", []);
    }

    private static void WriteChunk(Stream stream, string type, byte[] data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        stream.Write(number);
        byte[] typeBytes = Encoding.ASCII.GetBytes(type);
        stream.Write(typeBytes);
        stream.Write(data);
        uint crc = Crc(Crc(0xffffffff, typeBytes), data) ^ 0xffffffff;
        BinaryPrimitives.WriteUInt32BigEndian(number, crc);
        stream.Write(number);
    }

    /// <summary>Continue a CRC-32 (the PNG chunk checksum) over more bytes.</summary>
    private static uint Crc(uint crc, ReadOnlySpan<byte> bytes)
    {
        foreach (byte value in bytes)
        {
            crc = CrcTable[(crc ^ value) & 0xff] ^ (crc >> 8);
        }
        return crc;
    }

    private static uint[] CreateCrcTable()
    {
        var table = new uint[256];
        for (uint entry = 0; entry < 256; entry++)
        {
            uint value = entry;
            for (int bit = 0; bit < 8; bit++)
            {
                value = (value & 1) != 0 ? 0xedb88320 ^ (value >> 1) : value >> 1;
            }
            table[entry] = value;
        }
        return table;
    }
}
