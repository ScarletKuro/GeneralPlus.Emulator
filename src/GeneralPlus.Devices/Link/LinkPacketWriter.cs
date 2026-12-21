// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices;

/// <summary>
/// Cuts link packets into numbered chunks for a connection that carries small
/// messages and may lose some; <see cref="LinkPacketReader"/> reassembles them.
/// </summary>
/// <remarks>
/// Packets form one byte stream, each prefixed with its 16-bit little-endian
/// length, so small packets share a chunk and large ones span several. A chunk
/// starts with its sequence number and the offset of the first packet that
/// begins in it, which is where a reader resumes after a loss. Not thread-safe.
/// </remarks>
public sealed class LinkPacketWriter
{
    /// <summary>Bytes before a chunk's data: sequence number and first packet offset.</summary>
    internal const int ChunkHeader = 2;

    /// <summary>The first packet offset of a chunk in which no packet begins.</summary>
    internal const byte NoPacketStart = 0xff;

    /// <summary>Bytes before a packet's data in the stream: its length.</summary>
    internal const int PacketHeader = 2;

    // Offsets up to this fit the header byte without meaning NoPacketStart.
    private const int MaximumData = NoPacketStart;

    private readonly List<byte> _stream = [];
    // Stream positions at which queued packets begin, oldest first.
    private readonly Queue<long> _packetStarts = new();
    private long _position;
    private byte _sequence;

    /// <summary>Queued bytes not yet confirmed by <see cref="Advance"/>, packet lengths included.</summary>
    public int PendingBytes => _stream.Count;

    /// <summary>Queues a packet of at most 65535 bytes.</summary>
    public void Enqueue(ReadOnlySpan<byte> packet)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(packet.Length, ushort.MaxValue, nameof(packet));
        _packetStarts.Enqueue(_position + _stream.Count);
        _stream.Add((byte)packet.Length);
        _stream.Add((byte)(packet.Length >> 8));
        _stream.AddRange(packet);
    }

    /// <summary>
    /// The next chunk, at most <paramref name="maximumLength"/> bytes long, or null
    /// when nothing is queued. The same data is returned until <see cref="Advance"/>.
    /// </summary>
    public byte[]? NextChunk(int maximumLength)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maximumLength, ChunkHeader);
        if (_stream.Count == 0)
        {
            return null;
        }
        int length = Math.Min(Math.Min(maximumLength - ChunkHeader, MaximumData), _stream.Count);
        var chunk = new byte[ChunkHeader + length];
        chunk[0] = _sequence;
        chunk[1] = _packetStarts.TryPeek(out long start) && start < _position + length
            ? (byte)(start - _position)
            : NoPacketStart;
        _stream.CopyTo(0, chunk, ChunkHeader, length);
        return chunk;
    }

    /// <summary>Moves past a chunk from <see cref="NextChunk"/> that the connection accepted.</summary>
    public void Advance(byte[] chunk)
    {
        int length = chunk.Length - ChunkHeader;
        _stream.RemoveRange(0, length);
        _position += length;
        _sequence++;
        while (_packetStarts.TryPeek(out long start) && start < _position)
        {
            _packetStarts.Dequeue();
        }
    }

    /// <summary>Drops what is queued and starts a new stream, for a new connection.</summary>
    public void Reset()
    {
        _stream.Clear();
        _packetStarts.Clear();
        _position = 0;
        _sequence = 0;
    }
}
