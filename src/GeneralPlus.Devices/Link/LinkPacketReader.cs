// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices;

/// <summary>
/// Reassembles packets from the chunks of a <see cref="LinkPacketWriter"/>. After a
/// lost chunk it drops the packet it was assembling and resumes at the next packet
/// that begins in a received chunk. Not thread-safe.
/// </summary>
public sealed class LinkPacketReader
{
    private readonly List<byte> _stream = [];
    private byte _nextSequence;
    // Whether _stream begins at a packet start.
    private bool _synchronized;

    /// <summary>How many times chunks were missing before the one received.</summary>
    public int Losses { get; private set; }

    /// <summary>Takes one chunk and returns the packets it completes, in order.</summary>
    public IReadOnlyList<byte[]> Read(ReadOnlySpan<byte> chunk)
    {
        if (chunk.Length < LinkPacketWriter.ChunkHeader)
        {
            return [];
        }
        if (_synchronized && chunk[0] != _nextSequence)
        {
            Losses++;
            _stream.Clear();
            _synchronized = false;
        }
        _nextSequence = (byte)(chunk[0] + 1);
        ReadOnlySpan<byte> data = chunk[LinkPacketWriter.ChunkHeader..];
        if (!_synchronized)
        {
            byte start = chunk[1];
            if (start == LinkPacketWriter.NoPacketStart || start >= data.Length)
            {
                return [];
            }
            data = data[start..];
            _synchronized = true;
        }
        _stream.AddRange(data);
        return TakePackets();
    }

    /// <summary>Forgets the packet being assembled and waits for a packet start, for a new connection.</summary>
    public void Reset()
    {
        _stream.Clear();
        _synchronized = false;
    }

    private List<byte[]> TakePackets()
    {
        var packets = new List<byte[]>();
        int from = 0;
        while (_stream.Count - from >= LinkPacketWriter.PacketHeader)
        {
            int length = _stream[from] | (_stream[from + 1] << 8);
            int next = from + LinkPacketWriter.PacketHeader + length;
            if (_stream.Count < next)
            {
                break;
            }
            packets.Add([.. _stream[(from + LinkPacketWriter.PacketHeader)..next]]);
            from = next;
        }
        _stream.RemoveRange(0, from);
        return packets;
    }
}
