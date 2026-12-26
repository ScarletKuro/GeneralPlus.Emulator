// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;
using GeneralPlus.Web.Interop;

namespace GeneralPlus.Web.Emulation;

/// <summary>The link the page holds to another player, for the machine in the worker.</summary>
internal sealed class PageLinkTransport : ILinkTransport
{
    /// <inheritdoc/>
    public event Action<byte[]>? Received;

    /// <inheritdoc/>
    public void Send(byte[] packet) => WorkerBridge.SendLinkPacket(packet);

    /// <summary>The page passes on a packet from the other player.</summary>
    public void Receive(byte[] packet) => Received?.Invoke(packet);
}
