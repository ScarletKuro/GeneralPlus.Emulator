// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices;

/// <summary>
/// Links one machine to another device of the same kind through an <see cref="ILinkTransport"/>:
/// what this machine sends in sound or light reaches the other, at the emulated time its
/// firmware sent it. The firmware on both sides runs its own protocol; no port decodes it.
/// </summary>
/// <remarks>
/// Create, poll and dispose on the emulation thread; the transport may deliver packets on
/// any thread. A link is live input: it is neither recorded nor replayed.
/// </remarks>
public interface ILinkPort : IDisposable
{
    /// <summary>
    /// Whether this machine has run so far past the other device that the host must hold its
    /// next frame. False when no peer is present or it has gone silent.
    /// </summary>
    bool AheadOfPeer { get; }

    /// <summary>Sends what is waiting and this machine's emulated time; call once per frame, held frames included.</summary>
    void Poll();

    /// <summary>Reports what happened since the previous call and starts counting again.</summary>
    LinkPortStatistics TakeStatistics();
}
