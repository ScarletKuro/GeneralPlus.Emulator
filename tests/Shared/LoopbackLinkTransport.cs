// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;

namespace GeneralPlus.Testing;

/// <summary>Two linked devices in one process: what one end sends, the other receives at once.</summary>
internal static partial class LoopbackLinkTransport
{
    /// <summary>Creates two connected ends.</summary>
    public static (ILinkTransport First, ILinkTransport Second) CreatePair()
    {
        var first = new End();
        var second = new End();
        first.Peer = second;
        second.Peer = first;
        return (first, second);
    }
}
