// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of src/session.hpp. Explicit widths and little-endian storage.
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace GeneralPlus.Core.Storage;

internal sealed class SessionArchive : IDisposable
{
    private readonly MemoryStream _stream;
    private readonly BinaryReader? _reader;
    private readonly BinaryWriter? _writer;

    public bool Finished => _stream.Position == _stream.Length;
    [MemberNotNullWhen(true, nameof(_reader))]
    [MemberNotNullWhen(false, nameof(_writer))]
    public bool Reading
    {
        get
        {
            if (_reader is not null)
            {
                return true;
            }
            Debug.Assert(_writer is not null);
            return false;
        }
    }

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
