// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices;

public static partial class LoopbackLinkTransport
{
    private sealed class End : ILinkTransport
    {
        public End? Peer { get; set; }

        public event Action<byte[]>? Received;

        public void Send(byte[] packet)
        {
            Peer?.Received?.Invoke(packet);
        }
    }
}
