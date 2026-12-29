// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.Diagnostics;

namespace GeneralPlus.Devices;

// Agreeing on one time scale, and the light itself. Each device introduces itself with a
// random number and its time. The one with the larger number decides how the two times
// correspond and tells the other, so that both add up to exactly the delay each way. A
// device that has to move the time scale later raises its version; the newest counts.
public sealed partial class InfraredLinkPort
{
    // The sound link uses 1 and 2; a device that links the other way ignores these.
    private const byte HelloPacket = 3;
    private const byte JoinPacket = 4;
    private const byte LightPacket = 5;

    private const int HelloSize = 17;
    private const int JoinSize = 25;
    private const int LightHeader = 30;
    private const int ChangeSize = 5;
    private static readonly TimeSpan HelloInterval = TimeSpan.FromMilliseconds(300);

    private long _identity = NewIdentity();
    private long _peer;
    private long _helloSent;
    private bool _joined;
    // Adds up with a time of the other device to a time of this one.
    private long _offset;
    private int _version;
    // The other device's light is known until this time, last changed at that one, and is on or off. All by its time.
    private long _peerTime;
    private long _peerLight;
    private bool _peerLit;
    // It has stopped to wait for an answer.
    private bool _peerWaits;
    // Changes of this device's light: all of them, those the other has seen, and those it must see before its darkness counts as no answer.
    private int _changes;
    private int _seen;
    private int _mustBeSeen;
    // The other device's count of its changes, returned to it.
    private int _peerChanges;
    private long _peerHeard;

    private static long NewIdentity() => Random.Shared.NextInt64(1, long.MaxValue);

    private void SendHello()
    {
        _helloSent = Stopwatch.GetTimestamp();
        var packet = new byte[HelloSize];
        packet[0] = HelloPacket;
        BinaryPrimitives.WriteInt64LittleEndian(packet.AsSpan(1), _identity);
        BinaryPrimitives.WriteUInt64LittleEndian(packet.AsSpan(9), _machine.Cycles);
        _transport.Send(packet);
    }

    // The other device may not have been listening yet.
    private void RepeatHello()
    {
        if (Stopwatch.GetElapsedTime(_helloSent) >= HelloInterval)
        {
            SendHello();
        }
    }

    // The peer went silent. A new identity makes it agree on the times again when it returns.
    private void Leave()
    {
        _identity = NewIdentity();
        _peer = 0;
        Separate();
    }

    private void Separate()
    {
        _joined = false;
        _incoming.Clear();
        _outgoing.Clear();
        _lit = false;
    }

    private void Join(long offset, long peerTime)
    {
        _offset = offset;
        _version = 0;
        _peerTime = peerTime;
        _peerLight = long.MinValue / 2;
        _peerLit = false;
        _peerWaits = false;
        _changes = 0;
        _seen = 0;
        _mustBeSeen = 0;
        _peerChanges = 0;
        _outgoing.Clear();
        _peerHeard = Stopwatch.GetTimestamp();
        _joined = true;
    }

    private void TakePackets(long now)
    {
        while (_arrived.TryDequeue(out byte[]? packet))
        {
            switch (packet)
            {
                case [HelloPacket, ..] when packet.Length == HelloSize:
                    TakeHello(packet, now);
                    break;
                case [JoinPacket, ..] when packet.Length == JoinSize:
                    TakeJoin(packet, now);
                    break;
                case [LightPacket, ..] when _joined && packet.Length >= LightHeader && (packet.Length - LightHeader) % ChangeSize == 0:
                    TakeLight(packet, now);
                    break;
            }
        }
    }

    private void TakeHello(byte[] packet, long now)
    {
        long peer = BinaryPrimitives.ReadInt64LittleEndian(packet.AsSpan(1));
        long time = BinaryPrimitives.ReadInt64LittleEndian(packet.AsSpan(9));
        if (peer != _peer)
        {
            Separate();
            _peer = peer;
            SendHello();
        }
        if (_identity <= peer)
        {
            return;
        }
        if (!_joined)
        {
            Join(now - time, time);
        }
        var answer = new byte[JoinSize];
        answer[0] = JoinPacket;
        BinaryPrimitives.WriteInt64LittleEndian(answer.AsSpan(1), _identity);
        BinaryPrimitives.WriteInt64LittleEndian(answer.AsSpan(9), peer);
        BinaryPrimitives.WriteInt64LittleEndian(answer.AsSpan(17), -_offset);
        _transport.Send(answer);
    }

    private void TakeJoin(byte[] packet, long now)
    {
        if (BinaryPrimitives.ReadInt64LittleEndian(packet.AsSpan(1)) == _peer
            && BinaryPrimitives.ReadInt64LittleEndian(packet.AsSpan(9)) == _identity && !_joined)
        {
            long offset = BinaryPrimitives.ReadInt64LittleEndian(packet.AsSpan(17));
            Join(offset, now - offset);
        }
    }

    // Packet: kind, the time until which the light is known, this device's time scale and
    // its version, the changes sent and seen so far, and whether it waits for an answer; then
    // per change how many cycles before that time it was, and whether the light went on.
    private void SendLight(ulong now, bool waits = false)
    {
        _carrier.Advance(now);
        var packet = new byte[LightHeader + (_outgoing.Count * ChangeSize)];
        packet[0] = LightPacket;
        BinaryPrimitives.WriteUInt64LittleEndian(packet.AsSpan(1), now);
        BinaryPrimitives.WriteInt64LittleEndian(packet.AsSpan(9), _offset);
        BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(17), _version);
        BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(21), _changes);
        BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(25), _peerChanges);
        packet[29] = waits ? (byte)1 : (byte)0;
        Span<byte> rest = packet.AsSpan(LightHeader);
        foreach ((ulong time, bool lit) in _outgoing)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(rest, (uint)(now - time));
            rest[4] = lit ? (byte)1 : (byte)0;
            rest = rest[ChangeSize..];
        }
        _sentChanges += _outgoing.Count;
        _outgoing.Clear();
        _transport.Send(packet);
    }

    private void TakeLight(byte[] packet, long now)
    {
        long time = BinaryPrimitives.ReadInt64LittleEndian(packet.AsSpan(1));
        AdoptTimeScale(-BinaryPrimitives.ReadInt64LittleEndian(packet.AsSpan(9)), BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(17)));
        _peerChanges = BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(21));
        _seen = BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(25));
        _peerWaits = packet[29] != 0;
        bool moved = false;
        for (int index = LightHeader; index < packet.Length; index += ChangeSize)
        {
            long changed = time - BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(index));
            long arrival = Arrival(changed);
            long late = _lastRead - arrival;
            if (late >= 0)
            {
                _lateChanges++;
                _longestLate = Math.Max(_longestLate, late);
            }
            if (late >= 0 && StartsTransmission(changed) && !ExpectsAnswer(now))
            {
                // The program has already read darkness for this time: start the light now. When
                // both devices send at once neither can hear the other, as with real light.
                _offset += late + 1;
                moved = true;
            }
            _peerLight = changed;
            _peerLit = packet[index + 4] != 0;
            _incoming.Enqueue((changed, _peerLit));
            _receivedChanges++;
        }
        _peerTime = Math.Max(_peerTime, time);
        _peerHeard = Stopwatch.GetTimestamp();
        if (moved)
        {
            _version++;
            SendLight((ulong)now);
        }
    }

    private bool StartsTransmission(long changed) => !_peerLit && changed > _peerLight + _pause;

    // Both devices can move the time scale at once; the larger identity then decides again.
    private void AdoptTimeScale(long offset, int version)
    {
        if (version > _version || (version == _version && _peer > _identity))
        {
            _offset = offset;
            _version = version;
        }
    }
}
