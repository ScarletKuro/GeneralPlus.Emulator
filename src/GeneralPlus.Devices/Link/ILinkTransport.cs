// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices;

/// <summary>
/// Carries an <see cref="ILinkPort"/>'s packets to the other device and back:
/// in-process, over Bluetooth LE or any other connection. Packets are small and
/// must arrive in order; <see cref="Received"/> may be raised on any thread.
/// </summary>
public interface ILinkTransport
{
    /// <summary>Sends one packet to the other device.</summary>
    void Send(byte[] packet);

    /// <summary>A packet from the other device.</summary>
    event Action<byte[]>? Received;
}
