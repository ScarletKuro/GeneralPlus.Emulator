// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Storage;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class SpiImageEncodingTests
{
    // Both known board-family keys.
    [Theory]
    [InlineData(false, 0xdd0d)]
    [InlineData(true, 0xdd0d)]
    [InlineData(false, 0xc8a9)]
    [InlineData(true, 0xc8a9)]
    public void ScrambledImageLoadsInBothModesWithoutChangingTheSource(bool reference, int key)
    {
        using var files = new SaveTestFiles();
        byte[] plain = File.ReadAllBytes(files.RomPath);
        byte[] encoded = Encode(plain, (ushort)key);
        File.WriteAllBytes(files.RomPath, encoded);

        PersistentSession session = files.Load(reference);

        Assert.True(plain.AsSpan().SequenceEqual(session.Machine.Bus.Flash.Data.Span));
        Assert.True(encoded.AsSpan().SequenceEqual(File.ReadAllBytes(files.RomPath)));
        session.SaveSession(1000);
        Assert.True(new FileInfo(files.SavePath).Length < 65536);
        byte[] save = File.ReadAllBytes(files.SavePath);
        Assert.True(System.Security.Cryptography.SHA256.HashData(encoded).AsSpan().SequenceEqual(save.AsSpan(40, 32)));
        Assert.True(files.Load(reference).RestoreSession());
    }

    [Fact]
    public void UnrecognizedImageIsNotBlindlyTransformed()
    {
        using var files = new SaveTestFiles();
        byte[] image = File.ReadAllBytes(files.RomPath);
        image[0] ^= 1;
        File.WriteAllBytes(files.RomPath, image);

        PersistentSession session = files.Load(reference: true);

        Assert.True(image.AsSpan().SequenceEqual(session.Machine.Bus.Flash.Data.Span));
    }

    private static byte[] Encode(byte[] source, ushort key)
    {
        int[] order = [3, 1, 11, 9, 6, 14, 0, 2, 8, 7, 13, 15, 4, 5, 12, 10];
        var encoded = new byte[source.Length];
        for (int offset = 0; offset < source.Length; offset += 2)
        {
            int plain = BinaryPrimitives.ReadUInt16LittleEndian(source.AsSpan(offset));
            int scrambled = 0;
            for (int bit = 0; bit < 16; bit++)
            {
                scrambled |= ((plain >> (15 - bit)) & 1) << order[bit];
            }
            BinaryPrimitives.WriteUInt16LittleEndian(encoded.AsSpan(offset), (ushort)(scrambled ^ key));
        }
        return encoded;
    }
}
