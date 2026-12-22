// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of src/session.hpp. Explicit widths and little-endian storage.
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace GeneralPlus.Core.Storage;

internal sealed class SessionArchive : IDisposable
{
    private readonly MemoryStream _stream;
    private readonly BinaryReader? _reader;
    private readonly BinaryWriter? _writer;

    public bool Finished => _stream.Position == _stream.Length;
    [MemberNotNullWhen(true, nameof(_reader))]
    [MemberNotNullWhen(false, nameof(_writer))]
    public bool Reading => _reader is not null;

    public SessionArchive()
    {
        _stream = new MemoryStream();
        _writer = new BinaryWriter(_stream);
    }

    public SessionArchive(ReadOnlySpan<byte> bytes)
    {
        _stream = new MemoryStream(bytes.ToArray(), writable: false);
        _reader = new BinaryReader(_stream);
    }

    /// <summary>What has been written, until the next write.</summary>
    public ReadOnlySpan<byte> Written => _stream.GetBuffer().AsSpan(0, (int)_stream.Length);

    public byte[] ToArray()
    {
        return _stream.ToArray();
    }

    public byte U8(byte value)
    {
        if (Reading)
        {
            return _reader.ReadByte();
        }
        _writer.Write(value);
        return value;
    }

    public ushort U16(ushort value)
    {
        if (Reading)
        {
            return _reader.ReadUInt16();
        }
        _writer.Write(value);
        return value;
    }

    public short I16(short value)
    {
        return unchecked((short)U16((ushort)value));
    }

    public uint U32(uint value)
    {
        if (Reading)
        {
            return _reader.ReadUInt32();
        }
        _writer.Write(value);
        return value;
    }

    public int I32(int value)
    {
        return unchecked((int)U32((uint)value));
    }

    public ulong U64(ulong value)
    {
        if (Reading)
        {
            return _reader.ReadUInt64();
        }
        _writer.Write(value);
        return value;
    }

    public long I64(long value)
    {
        return unchecked((long)U64((ulong)value));
    }

    public bool Boolean(bool value)
    {
        byte bits = U8(value ? (byte)1 : (byte)0);
        if (bits > 1)
        {
            throw new InvalidDataException("Invalid session boolean.");
        }
        return bits != 0;
    }

    public double Real(double value)
    {
        double result = BitConverter.UInt64BitsToDouble(U64(BitConverter.DoubleToUInt64Bits(value)));
        if (_reader is not null && !double.IsFinite(result))
        {
            throw new InvalidDataException("Invalid session audio clock.");
        }
        return result;
    }

    public void Values(byte[] values)
    {
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = U8(values[i]);
        }
    }

    public void Values(ushort[] values)
    {
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = U16(values[i]);
        }
    }

    public void Values(short[] values)
    {
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = I16(values[i]);
        }
    }

    public void Values(Span<uint> values)
    {
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = U32(values[i]);
        }
    }

    public void Values(ulong[] values)
    {
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = U64(values[i]);
        }
    }

    public void Values(long[] values)
    {
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = I64(values[i]);
        }
    }

    /// <summary>Large memory, whose all-zero pages take a single byte each.</summary>
    /// <param name="words">The memory; a whole number of pages.</param>
    public void SparseWords(Span<ushort> words)
    {
        const int pageWords = 2048;
        for (int start = 0; start < words.Length; start += pageWords)
        {
            Span<ushort> page = words.Slice(start, pageWords);
            // Words are little-endian in the archive, as on every supported host.
            Span<byte> bytes = MemoryMarshal.AsBytes(page);
            bool used = Boolean(!Reading && page.ContainsAnyExcept((ushort)0));
            if (Reading)
            {
                if (used)
                {
                    _stream.ReadExactly(bytes);
                }
                else
                {
                    page.Clear();
                }
            }
            else if (used)
            {
                _writer.Write(bytes);
            }
        }
    }

    public void Values(bool[] values)
    {
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = Boolean(values[i]);
        }
    }

    public void Values(double[] values)
    {
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = Real(values[i]);
        }
    }

    public void Queue(Queue<ushort> values, int limit)
    {
        uint count = U32((uint)values.Count);
        if (count > limit)
        {
            throw new InvalidDataException("Invalid session FIFO size.");
        }
        if (_reader is not null)
        {
            values.Clear();
            for (int i = 0; i < count; i++)
            {
                values.Enqueue(U16(0));
            }
        }
        else
        {
            foreach (ushort value in values)
            {
                U16(value);
            }
        }
    }

    public void Queue(Queue<byte> values, int limit)
    {
        uint count = U32((uint)values.Count);
        if (count > limit)
        {
            throw new InvalidDataException("Invalid session FIFO size.");
        }
        if (_reader is not null)
        {
            values.Clear();
            for (int i = 0; i < count; i++)
            {
                values.Enqueue(U8(0));
            }
        }
        else
        {
            foreach (byte value in values)
            {
                U8(value);
            }
        }
    }

    public void Dispose()
    {
        _writer?.Dispose();
        _reader?.Dispose();
        _stream.Dispose();
    }
}
