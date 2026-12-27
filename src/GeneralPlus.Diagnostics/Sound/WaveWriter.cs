// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Diagnostics.Sound;

/// <summary>
/// Writes the machine's interleaved stereo samples, 16-bit at <see cref="PcmFormat.SampleRate"/>,
/// to a new WAV file, completing the header when disposed.
/// </summary>
public sealed class WaveWriter : IDisposable
{
    private const int HeaderBytes = 44;
    private readonly FileStream _file;
    private long _dataBytes;

    /// <summary>Creates the file; an existing file is refused rather than overwritten.</summary>
    public WaveWriter(string path)
    {
        _file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        _file.Write(new byte[HeaderBytes]);
    }

    /// <summary>Appends one frame's interleaved left/right samples.</summary>
    public void Append(ReadOnlySpan<short> samples)
    {
        Span<byte> bytes = stackalloc byte[2];
        foreach (short sample in samples)
        {
            BinaryPrimitives.WriteInt16LittleEndian(bytes, sample);
            _file.Write(bytes);
        }
        _dataBytes += samples.Length * 2L;
    }

    /// <summary>Completes the header and closes the file.</summary>
    public void Dispose()
    {
        Span<byte> header = stackalloc byte[HeaderBytes];
        "RIFF"u8.CopyTo(header);
        BinaryPrimitives.WriteUInt32LittleEndian(header[4..], checked((uint)(HeaderBytes - 8 + _dataBytes)));
        "WAVEfmt "u8.CopyTo(header[8..]);
        BinaryPrimitives.WriteUInt32LittleEndian(header[16..], 16);
        BinaryPrimitives.WriteUInt16LittleEndian(header[20..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(header[22..], 2);
        BinaryPrimitives.WriteUInt32LittleEndian(header[24..], PcmFormat.SampleRate);
        BinaryPrimitives.WriteUInt32LittleEndian(header[28..], PcmFormat.SampleRate * PcmFormat.BytesPerFrame);
        BinaryPrimitives.WriteUInt16LittleEndian(header[32..], 4);
        BinaryPrimitives.WriteUInt16LittleEndian(header[34..], 16);
        "data"u8.CopyTo(header[36..]);
        BinaryPrimitives.WriteUInt32LittleEndian(header[40..], checked((uint)_dataBytes));
        _file.Position = 0;
        _file.Write(header);
        _file.Dispose();
    }
}
