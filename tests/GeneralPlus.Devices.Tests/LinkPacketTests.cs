// SPDX-License-Identifier: GPL-2.0-or-later
using Xunit;

namespace GeneralPlus.Devices.Tests;

public sealed class LinkPacketTests
{
    private const int ChunkLength = 20;

    [Fact]
    public void SmallPacketsShareAChunkAndArriveSeparately()
    {
        var writer = new LinkPacketWriter();
        byte[][] packets = [[1, 2, 3], [], [4]];
        foreach (byte[] packet in packets)
        {
            writer.Enqueue(packet);
        }

        List<byte[]> chunks = TakeChunks(writer);

        byte[] chunk = Assert.Single(chunks);
        Assert.Equal(packets, new LinkPacketReader().Read(chunk));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(20)]
    [InlineData(244)]
    [InlineData(517)]
    public void LargePacketsSpanChunksOfAnyLength(int chunkLength)
    {
        var writer = new LinkPacketWriter();
        byte[][] packets = [Packet(1, 700), Packet(2, 1), Packet(3, 255)];
        foreach (byte[] packet in packets)
        {
            writer.Enqueue(packet);
        }

        List<byte[]> chunks = TakeChunks(writer, chunkLength);

        Assert.All(chunks, chunk => Assert.InRange(chunk.Length, 3, chunkLength));
        Assert.Equal(packets, ReadAll(new LinkPacketReader(), chunks));
        Assert.Equal(0, writer.PendingBytes);
    }

    [Fact]
    public void ARefusedChunkIsOfferedAgain()
    {
        var writer = new LinkPacketWriter();
        writer.Enqueue(Packet(1, 30));

        byte[]? refused = writer.NextChunk(ChunkLength);
        // More data queued meanwhile must not disturb what is sent.
        writer.Enqueue(Packet(2, 5));

        Assert.NotNull(refused);
        Assert.Equal(refused, writer.NextChunk(ChunkLength));
        Assert.Equal([Packet(1, 30), Packet(2, 5)], ReadAll(new LinkPacketReader(), TakeChunks(writer)));
    }

    [Fact]
    public void ALostChunkCostsOnlyThePacketsInIt()
    {
        var writer = new LinkPacketWriter();
        // Lengths included, packets begin at 0, 12, 52 and 60 of the stream; chunks hold 18 bytes.
        byte[][] packets = [Packet(1, 10), Packet(2, 38), Packet(3, 6), Packet(4, 6)];
        foreach (byte[] packet in packets)
        {
            writer.Enqueue(packet);
        }
        List<byte[]> chunks = TakeChunks(writer);
        var reader = new LinkPacketReader();

        // The second chunk holds only the middle of packet 2.
        chunks.RemoveAt(1);

        Assert.Equal([packets[0], packets[2], packets[3]], ReadAll(reader, chunks));
        Assert.Equal(1, reader.Losses);
    }

    [Fact]
    public void AfterALossChunksWithoutAPacketStartAreSkipped()
    {
        var writer = new LinkPacketWriter();
        writer.Enqueue(Packet(1, 100));
        writer.Enqueue(Packet(2, 4));
        List<byte[]> chunks = TakeChunks(writer);
        var reader = new LinkPacketReader();

        chunks.RemoveAt(0);

        Assert.Equal([Packet(2, 4)], ReadAll(reader, chunks));
    }

    [Fact]
    public void SequenceNumbersWrapWithoutCountingALoss()
    {
        var writer = new LinkPacketWriter();
        var reader = new LinkPacketReader();
        for (int index = 0; index < 600; index++)
        {
            byte[] packet = Packet(index, 16);
            writer.Enqueue(packet);
            Assert.Equal([packet], ReadAll(reader, TakeChunks(writer)));
        }
        Assert.Equal(0, reader.Losses);
    }

    [Theory]
    [InlineData(255)]
    [InlineData(256)]
    public void ALossAtTheSequenceWrapIsNoticed(int lost)
    {
        var writer = new LinkPacketWriter();
        var reader = new LinkPacketReader();
        var received = new List<byte[]>();
        for (int index = 0; index < 260; index++)
        {
            writer.Enqueue(Packet(index, 16));
            byte[] chunk = Assert.Single(TakeChunks(writer));
            if (index != lost)
            {
                received.AddRange(reader.Read(chunk));
            }
        }
        Assert.Equal(259, received.Count);
        Assert.Equal(1, reader.Losses);
    }

    [Fact]
    public void AReconnectDropsHalfSentPacketsOnBothSides()
    {
        var writer = new LinkPacketWriter();
        var reader = new LinkPacketReader();
        writer.Enqueue(Packet(1, 100));
        byte[]? first = writer.NextChunk(ChunkLength);
        Assert.NotNull(first);
        writer.Advance(first);
        Assert.Empty(reader.Read(first));

        writer.Reset();
        reader.Reset();
        writer.Enqueue(Packet(2, 40));

        Assert.Equal([Packet(2, 40)], ReadAll(reader, TakeChunks(writer)));
        Assert.Equal(0, reader.Losses);
    }

    [Fact]
    public void MalformedChunksAreIgnored()
    {
        var reader = new LinkPacketReader();

        Assert.Empty(reader.Read([]));
        Assert.Empty(reader.Read([0]));
        // A first packet offset beyond the data.
        Assert.Empty(reader.Read([0, 9, 1, 0, 7]));
        Assert.Equal([[7]], reader.Read([1, 0, 1, 0, 7]));
    }

    [Fact]
    public void RandomLossesNeverAlterOrReorderPackets()
    {
        var random = new Random(1);
        for (int run = 0; run < 200; run++)
        {
            var writer = new LinkPacketWriter();
            var reader = new LinkPacketReader();
            var received = new List<byte[]>();
            int chunkLength = random.Next(3, 245);
            for (int index = 0; index < 100; index++)
            {
                writer.Enqueue(Packet(index, random.Next(2, 120)));
                if (random.Next(3) == 0)
                {
                    foreach (byte[] chunk in TakeChunks(writer, chunkLength))
                    {
                        if (random.Next(20) != 0)
                        {
                            received.AddRange(reader.Read(chunk));
                        }
                    }
                }
            }
            int previous = -1;
            foreach (byte[] packet in received)
            {
                Assert.True(packet[0] > previous, $"run {run}: packet {packet[0]} after {previous}");
                Assert.Equal(Packet(packet[0], packet.Length), packet);
                previous = packet[0];
            }
            Assert.NotEmpty(received);
        }
    }

    // Data that identifies the packet: its number, then a pattern of it.
    private static byte[] Packet(int number, int length)
    {
        var packet = new byte[length];
        for (int index = 0; index < length; index++)
        {
            packet[index] = (byte)(index == 0 ? number : (number * 31) + index);
        }
        return packet;
    }

    private static List<byte[]> TakeChunks(LinkPacketWriter writer, int chunkLength = ChunkLength)
    {
        var chunks = new List<byte[]>();
        while (writer.NextChunk(chunkLength) is { } chunk)
        {
            writer.Advance(chunk);
            chunks.Add(chunk);
        }
        return chunks;
    }

    private static List<byte[]> ReadAll(LinkPacketReader reader, List<byte[]> chunks)
    {
        return [.. chunks.SelectMany(chunk => reader.Read(chunk))];
    }
}
