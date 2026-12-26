// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Devices;
using GeneralPlus.Web.Interop;

namespace GeneralPlus.Web.Emulation;

/// <summary>The link the page holds to another player, for the machine in the worker.</summary>
internal sealed class PageLinkTransport : IWaitingLinkTransport
{
    /// <summary>Creates the worker's end; <paramref name="canWait"/> tells whether the page prepared waiting.</summary>
    public PageLinkTransport(bool canWait)
    {
        CanWait = canWait;
    }

    /// <summary>Whether <see cref="WaitForPackets"/> works, which an infrared link needs.</summary>
    public bool CanWait { get; }

    /// <inheritdoc/>
    public event Action<byte[]>? Received;

    /// <inheritdoc/>
    public void Send(byte[] packet) => WorkerBridge.SendLinkPacket(packet);

    /// <inheritdoc/>
    public bool WaitForPackets(TimeSpan longest)
    {
        if (!CanWait || WorkerBridge.WaitForLinkPackets((int)Math.Ceiling(longest.TotalMilliseconds)) is not { } packets)
        {
            return false;
        }
        // Each packet follows its 16-bit length.
        for (int start = 0; start < packets.Length;)
        {
            int length = BinaryPrimitives.ReadUInt16LittleEndian(packets.AsSpan(start));
            start += sizeof(ushort);
            Receive(packets[start..(start + length)]);
            start += length;
        }
        return true;
    }

    /// <summary>The page passes on a packet from the other player.</summary>
    public void Receive(byte[] packet) => Received?.Invoke(packet);
}
