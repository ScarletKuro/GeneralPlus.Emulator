// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;

namespace GeneralPlus.Devices.Tests;

/// <summary>A transport as in the browser: packets come between frames, or when the port waits for them.</summary>
internal sealed class PulledLinkTransport : IWaitingLinkTransport
{
    private readonly ILinkTransport _inner;
    private readonly Queue<byte[]> _held = new();

    public PulledLinkTransport(ILinkTransport inner)
    {
        _inner = inner;
        inner.Received += _held.Enqueue;
    }

    public event Action<byte[]>? Received;

    /// <summary>What the other device does while this one waits; null when the host cannot wait.</summary>
    public Action? OtherDevice { get; set; }

    public int Waits { get; private set; }

    public void Send(byte[] packet) => _inner.Send(packet);

    public bool WaitForPackets(TimeSpan longest)
    {
        Waits++;
        if (OtherDevice is null)
        {
            return false;
        }
        OtherDevice();
        Deliver();
        return true;
    }

    /// <summary>Hands over what has arrived, as between two frames.</summary>
    public void Deliver()
    {
        while (_held.TryDequeue(out byte[]? packet))
        {
            Received?.Invoke(packet);
        }
    }
}
