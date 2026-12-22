// SPDX-License-Identifier: GPL-2.0-or-later
using System.IO.Compression;
using System.Security.Cryptography;

namespace GeneralPlus.Core.Storage;

/// <summary>The end shared by both save containers: a header, compressed contents and a digest of all before it.</summary>
internal static class ContainerCompression
{
    /// <summary>Builds the container; every step but the last yields null.</summary>
    /// <param name="header">Uncompressed start of the container.</param>
    /// <param name="contents">What to compress, as one stream.</param>
    /// <param name="level">Compression level.</param>
    /// <param name="sliceSize">Bytes compressed in one step.</param>
    public static IEnumerable<byte[]?> Encode(byte[] header, ReadOnlyMemory<byte>[] contents, CompressionLevel level, int sliceSize)
    {
        using var output = new MemoryStream();
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        output.Write(header);
        int digested = 0;
        using (var compressor = new DeflateStream(output, level, leaveOpen: true))
        {
            foreach (ReadOnlyMemory<byte> part in contents)
            {
                for (int start = 0; start < part.Length; start += sliceSize)
                {
                    compressor.Write(part.Span.Slice(start, Math.Min(sliceSize, part.Length - start)));
                    digested = Digest(digest, output, digested);
                    yield return null;
                }
            }
        }
        Digest(digest, output, digested);
        output.Write(digest.GetHashAndReset());
        yield return output.ToArray();
    }

    private static int Digest(IncrementalHash digest, MemoryStream output, int start)
    {
        int end = checked((int)output.Length);
        digest.AppendData(output.GetBuffer(), start, end - start);
        return end;
    }
}
