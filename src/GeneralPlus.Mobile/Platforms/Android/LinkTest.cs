// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.Diagnostics;
using Android.Content;

namespace GeneralPlus.Mobile;

/// <summary>
/// Measures the Bluetooth link without a game, for diagnosing phones whose link fails:
/// started with the extra <c>linktest</c> (<c>host</c> or <c>join</c>), each side sends
/// numbered packets of <c>size</c> bytes <c>rate</c> times a second and logs every two
/// seconds what it sent, what arrived, sequence numbers lost and the longest silence.
/// </summary>
internal sealed class LinkTest
{
    private const byte Marker = 0xEE;
    private static readonly TimeSpan ReportInterval = TimeSpan.FromSeconds(2);

    private readonly BleLinkTransport _transport;
    private readonly int _rate;
    private readonly int _size;
    private readonly Lock _gate = new();
    private uint _expected;
    private long _received;
    private long _lost;
    private long _lastArrival;
    private double _longestGap;

    private LinkTest(BleLinkTransport transport, int rate, int size)
    {
        _transport = transport;
        _rate = rate;
        _size = size;
        transport.Received += Receive;
    }

    public static void Start(Context context, bool host, int rate, int size)
    {
        BleLinkTransport.Log($"linktest: {(host ? "host" : "join")}, {rate} packets/s of {size} bytes");
        BleLinkTransport transport = BleLinkTransport.Start(context, host,
            status => BleLinkTransport.Log($"linktest: {status.State} {status.Message}"));
        var test = new LinkTest(transport, Math.Clamp(rate, 1, 1000), Math.Clamp(size, 5, 4096));
        new Thread(test.Run) { IsBackground = true, Name = "Link test" }.Start();
    }

    private void Run()
    {
        while (!_transport.Connected)
        {
            Thread.Sleep(50);
        }
        long interval = Stopwatch.Frequency / _rate;
        long next = Stopwatch.GetTimestamp();
        long report = next;
        uint sequence = 0;
        long sent = 0;
        while (true)
        {
            var packet = new byte[_size];
            packet[0] = Marker;
            BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(1), sequence++);
            _transport.Send(packet);
            sent++;
            if (Stopwatch.GetTimestamp() - report >= ReportInterval.TotalSeconds * Stopwatch.Frequency)
            {
                report = Stopwatch.GetTimestamp();
                Report(sent);
                sent = 0;
            }
            next += interval;
            long wait = next - Stopwatch.GetTimestamp();
            if (wait > 0)
            {
                Thread.Sleep(TimeSpan.FromSeconds((double)wait / Stopwatch.Frequency));
            }
        }
    }

    private void Receive(byte[] packet)
    {
        if (packet.Length < 5 || packet[0] != Marker)
        {
            return;
        }
        uint sequence = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(1));
        long now = Stopwatch.GetTimestamp();
        lock (_gate)
        {
            if (sequence > _expected)
            {
                _lost += sequence - _expected;
            }
            _expected = sequence + 1;
            _received++;
            if (_lastArrival != 0)
            {
                _longestGap = Math.Max(_longestGap, Stopwatch.GetElapsedTime(_lastArrival, now).TotalMilliseconds);
            }
            _lastArrival = now;
        }
    }

    private void Report(long sent)
    {
        long received;
        long lost;
        double gap;
        lock (_gate)
        {
            received = _received;
            lost = _lost;
            // A link that has gone silent shows as one gap still growing.
            gap = _lastArrival == 0 ? 0 : Math.Max(_longestGap, Stopwatch.GetElapsedTime(_lastArrival).TotalMilliseconds);
            _received = 0;
            _lost = 0;
            _longestGap = 0;
        }
        BleLinkTransport.Log($"linktest: {sent} sent, {received} received, {lost} lost, longest gap {gap:F0} ms; "
            + _transport.TakeStatistics());
    }
}
