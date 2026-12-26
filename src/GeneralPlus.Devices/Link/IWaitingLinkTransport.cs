// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices;

/// <summary>
/// A transport for a host with a single thread: while the machine runs, no packet can arrive
/// by itself, so a port that must have one asks for it here.
/// </summary>
public interface IWaitingLinkTransport : ILinkTransport
{
    /// <summary>
    /// Blocks until packets arrive, raising <see cref="ILinkTransport.Received"/> for each, or
    /// until <paramref name="longest"/> has passed. Returns false when the host cannot wait.
    /// </summary>
    bool WaitForPackets(TimeSpan longest);
}
