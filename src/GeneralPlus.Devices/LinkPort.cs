// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using GeneralPlus.Core.Hardware;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices;

/// <summary>
/// Links one machine to another device through an <see cref="ILinkTransport"/>.
/// The profile's PWM timer is the speaker: its tone changes are sent, timestamped
/// in emulated time. Tones received from the other device become this machine's
/// microphone signal. The firmware on both sides runs its own protocol; nothing
/// here decodes it.
/// </summary>
/// <remarks>
/// Create, poll and dispose on the emulation thread; the transport may deliver
/// packets on any thread. A link is live input: it is neither recorded nor
/// replayed.
/// <para>
/// The firmware times its protocol in emulated time, which two devices only
/// share while they run at the same speed. Each poll therefore also sends this
/// machine's emulated time, and a host must not run a frame while
/// <see cref="AheadOfPeer"/> is true: the faster device waits for the slower
/// one, so both run at its pace while linked and every tone keeps the length
/// its firmware gave it.
/// </para>
/// </remarks>
public sealed class LinkPort : IDisposable
{
    private const byte TonePacket = 1;
    private const byte TimePacket = 2;

    // A peer silent this long (wall time) has gone: stop waiting for it.
    private static readonly TimeSpan PeerTimeout = TimeSpan.FromSeconds(2);
    private const int HeaderSize = 14;
    private const int ChangeSize = 8;
    private const int MaximumChanges = 64;

    // Received tones play this long after they could first, absorbing transport jitter.
    private const ulong Delay = Gpl951xx.TimebaseHz * 15 / 100;

    // A tone that would already be this old is from before the receiver was listening.
    private const ulong Horizon = Gpl951xx.TimebaseHz * 2;

    // Changes kept while the receiver is not sampling its microphone.
    private const int MaximumWaiting = 4096;

    private readonly Gpl951xx _machine;
    private readonly ILinkTransport _transport;
    private readonly int _timer;
    private readonly double _level;

    private readonly List<(ulong Time, uint Period)> _outgoing = [];
    private ulong _outgoingCountHz;
    private uint _lastSentPeriod = uint.MaxValue;
    private ulong _lastSentCountHz;

    private readonly ConcurrentQueue<(ulong Time, double Frequency)> _arrived = new();
    private readonly Queue<(ulong Time, double Frequency)> _scheduled = new();
    private bool _anchored;
    private long _offset;
    private double _frequency;
    private double _phase;
    private ulong _lastSample;

    // The peer's latest emulated time and when it arrived; written on any thread.
    private long _peerTime = -1;
    private long _peerSeen;

    /// <summary>Connects <paramref name="machine"/>'s speaker and microphone to <paramref name="transport"/>.</summary>
    public LinkPort(Gpl951xx machine, LinkProfile profile, ILinkTransport transport)
    {
        _machine = machine;
        _transport = transport;
        _timer = profile.Timer[0] - 'A';
        _level = profile.Level;
        machine.PwmOutputChanged = Send;
        machine.MicrophoneSignal = Signal;
        transport.Received += Receive;
        Send(machine.PwmOutputOf(_timer));
    }

    /// <summary>Sends tone changes still waiting for a full packet and this machine's emulated time; call once per frame.</summary>
    public void Poll()
    {
        Flush();
        var packet = new byte[9];
        packet[0] = TimePacket;
        BinaryPrimitives.WriteUInt64LittleEndian(packet.AsSpan(1), _machine.Cycles);
        _transport.Send(packet);
    }

    /// <summary>
    /// Whether this machine has run past everything it has heard from the
    /// other device, by more than the replay delay, so the host must hold its
    /// next frame. False when no peer is present or it has gone silent.
    /// </summary>
    /// <remarks>Read on the emulation thread.</remarks>
    public bool AheadOfPeer
    {
        get
        {
            long peer = Volatile.Read(ref _peerTime);
            if (peer < 0 || Stopwatch.GetElapsedTime(Volatile.Read(ref _peerSeen)) > PeerTimeout)
            {
                _anchored = false;
                return false;
            }
            long now = (long)_machine.Cycles;
            // A new session, or a peer whose time jumped (reset or restored):
            // its present plays one replay delay from now.
            if (!_anchored || peer + _offset > now + (long)Horizon || peer + _offset + (long)Horizon < now)
            {
                _offset = now + (long)Delay - peer;
                _anchored = true;
            }
            return now > peer + _offset;
        }
    }

    /// <summary>Disconnects the speaker and microphone; both this microphone and the other device's fall silent.</summary>
    public void Dispose()
    {
        if (_lastSentPeriod != 0)
        {
            _lastSentPeriod = 0;
            _outgoing.Add((_machine.Cycles, 0));
        }
        Flush();
        _transport.Received -= Receive;
        _machine.PwmOutputChanged = null;
        _machine.MicrophoneSignal = null;
    }

    private void Send(PwmOutput output)
    {
        if (output.Timer != _timer)
        {
            return;
        }
        // Period 0 means silence: disabled, or clocked from outside.
        uint period = output.Enabled && output.CountHz != 0 ? output.Period : 0;
        // The same period at another counting rate is another tone.
        if (period == _lastSentPeriod && (period == 0 || output.CountHz == _lastSentCountHz))
        {
            return;
        }
        if (_outgoing.Count != 0 && output.CountHz != _outgoingCountHz && period != 0)
        {
            Flush();
        }
        if (period != 0)
        {
            _outgoingCountHz = output.CountHz;
        }
        _lastSentPeriod = period;
        _lastSentCountHz = output.CountHz;
        _outgoing.Add((output.Time, period));
        if (_outgoing.Count == MaximumChanges)
        {
            Flush();
        }
    }

    // Packet: kind, first change time, count rate, change count; then per change
    // the ticks since the previous one, the period minus one and an on flag.
    private void Flush()
    {
        if (_outgoing.Count == 0)
        {
            return;
        }
        var packet = new byte[HeaderSize + _outgoing.Count * ChangeSize];
        packet[0] = TonePacket;
        BinaryPrimitives.WriteUInt64LittleEndian(packet.AsSpan(1), _outgoing[0].Time);
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(9), (uint)Math.Min(_outgoingCountHz, uint.MaxValue));
        packet[13] = (byte)_outgoing.Count;
        ulong previous = _outgoing[0].Time;
        for (int index = 0; index < _outgoing.Count; index++)
        {
            (ulong time, uint period) = _outgoing[index];
            Span<byte> change = packet.AsSpan(HeaderSize + index * ChangeSize, ChangeSize);
            BinaryPrimitives.WriteUInt32LittleEndian(change, (uint)Math.Min(time - previous, uint.MaxValue));
            BinaryPrimitives.WriteUInt16LittleEndian(change[4..], (ushort)(period == 0 ? 0 : period - 1));
            BinaryPrimitives.WriteUInt16LittleEndian(change[6..], (ushort)(period == 0 ? 0 : 1));
            previous = time;
        }
        _outgoing.Clear();
        _transport.Send(packet);
    }

    // Any thread: decode and queue only; the machine is not touched here.
    private void Receive(byte[] packet)
    {
        if (packet.Length == 9 && packet[0] == TimePacket)
        {
            Volatile.Write(ref _peerTime, (long)Math.Min(BinaryPrimitives.ReadUInt64LittleEndian(packet.AsSpan(1)), long.MaxValue));
            Volatile.Write(ref _peerSeen, Stopwatch.GetTimestamp());
            return;
        }
        if (packet.Length < HeaderSize || packet[0] != TonePacket
            || packet.Length != HeaderSize + packet[13] * ChangeSize)
        {
            return;
        }
        ulong time = BinaryPrimitives.ReadUInt64LittleEndian(packet.AsSpan(1));
        uint countHz = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(9));
        for (int index = 0; index < packet[13]; index++)
        {
            ReadOnlySpan<byte> change = packet.AsSpan(HeaderSize + index * ChangeSize, ChangeSize);
            time += BinaryPrimitives.ReadUInt32LittleEndian(change);
            bool on = BinaryPrimitives.ReadUInt16LittleEndian(change[6..]) != 0;
            uint period = BinaryPrimitives.ReadUInt16LittleEndian(change[4..]) + 1u;
            _arrived.Enqueue((time, on && countHz != 0 ? (double)countHz / period : 0));
            if (_arrived.Count > MaximumWaiting)
            {
                _arrived.TryDequeue(out _);
            }
        }
    }

    // The microphone signal at master tick time, on the emulation thread.
    private short Signal(ulong time)
    {
        Schedule(time);
        while (_scheduled.Count != 0 && _scheduled.Peek().Time <= time)
        {
            _frequency = _scheduled.Dequeue().Frequency;
        }
        ulong elapsed = time > _lastSample ? time - _lastSample : 0;
        _lastSample = time;
        if (_frequency == 0)
        {
            _phase = 0;
            return 0;
        }
        _phase = (_phase + 2 * Math.PI * _frequency * elapsed / Gpl951xx.TimebaseHz) % (2 * Math.PI);
        return (short)Math.Round(_level * Math.Sin(_phase));
    }

    // Maps remote emulated time onto local emulated time: a fixed offset, set
    // when a session's tones start arriving and pushed later, never earlier,
    // when a tone arrives too late to play on time. Tone durations survive.
    private void Schedule(ulong time)
    {
        if (_arrived.IsEmpty)
        {
            return;
        }
        var arrived = new List<(ulong Time, double Frequency)>();
        while (_arrived.TryDequeue(out (ulong Time, double Frequency) change))
        {
            arrived.Add(change);
        }
        // The newest change is about the other device's present. Anything far
        // older came while this one was not listening and only delays the rest.
        ulong newest = arrived[^1].Time;
        arrived.RemoveAll(change => change.Time + Horizon < newest);
        // A change that would play far ahead means the offset came from stale
        // changes; with nothing pending, one that would play long ago means a
        // pause. Either way the changes start a new session.
        long first = (long)arrived[0].Time + _offset;
        if (!_anchored || first > (long)(time + 2 * Delay)
            || (_scheduled.Count == 0 && first + (long)Horizon < (long)time))
        {
            _offset = (long)(time + Delay) - (long)arrived[0].Time;
            _anchored = true;
        }
        foreach ((ulong Time, double Frequency) change in arrived)
        {
            long local = (long)change.Time + _offset;
            if (local < (long)time)
            {
                _offset += (long)time - local;
                local = (long)time;
            }
            _scheduled.Enqueue(((ulong)local, change.Frequency));
            if (_scheduled.Count > MaximumWaiting)
            {
                _scheduled.Dequeue();
            }
        }
    }
}
