// SPDX-License-Identifier: GPL-2.0-or-later
using System.Collections.Concurrent;
using System.Diagnostics;
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Devices;

/// <summary>Points two devices' infrared LEDs and receivers at each other.</summary>
/// <remarks>
/// Infrared protocols answer within milliseconds, sooner than packets travel, so the two
/// machines share one time scale: light reaches the other device exactly
/// <see cref="DelayMilliseconds"/> later in emulated time, however long its packet took.
/// While both are dark they run freely, only staying near each other by
/// <see cref="AheadOfPeer"/>. Light that then arrives for a time already past moves the
/// time scale, so that it starts now and keeps its rhythm. A program that reads its
/// receiver waits for the other device in two cases: while that device is sending, and
/// for a while after its own light, when an answer may come.
/// </remarks>
public sealed partial class InfraredLinkPort : ILinkPort
{
    /// <summary>How much later light arrives, in emulated time. It must stay well below the time firmware allows for an answer.</summary>
    public const int DelayMilliseconds = 5;

    // Darkness this long ends a transmission. Within one, a start pulse is followed by up to 6 ms of it.
    private const int PauseMilliseconds = 10;

    // How long after its own light a program may still expect the answer.
    private const int AnswerMilliseconds = 35;

    // How far a device that is not reading its receiver may run ahead.
    private const int SlackMilliseconds = 150;

    // A peer this late (wall time) has been paused or has gone: continue in the dark.
    private static readonly TimeSpan PeerTimeout = TimeSpan.FromMilliseconds(500);

    private readonly IInfraredMachine _machine;
    private readonly ILinkTransport _transport;
    private readonly InfraredCarrier _carrier;
    private readonly long _delay;
    private readonly long _slack;
    private readonly long _pause;
    private readonly long _answer;

    // Filled by the transport on any thread; everything else belongs to the emulation thread.
    private readonly ConcurrentQueue<byte[]> _arrived = new();
    private readonly AutoResetEvent _arrival = new(false);

    private readonly List<(ulong Time, bool Lit)> _outgoing = [];
    // By the other device's time.
    private readonly Queue<(long Time, bool Lit)> _incoming = new();
    private bool _lit;
    private long _lastRead;
    // When this device's light last changed.
    private long _ownLight = long.MinValue / 2;
    // Whether that light began by itself, so that an answer may come; it was no answer itself.
    private bool _asked;

    private long _sentChanges;
    private long _receivedChanges;
    private long _lateChanges;
    private long _longestLate;
    private long _heldFrames;
    private long _waited;

    /// <summary>Connects <paramref name="machine"/>'s LED and receiver to <paramref name="transport"/>.</summary>
    public InfraredLinkPort(IInfraredMachine machine, ILinkTransport transport)
    {
        _machine = machine;
        _transport = transport;
        _delay = Cycles(DelayMilliseconds);
        _slack = Cycles(SlackMilliseconds);
        _pause = Cycles(PauseMilliseconds);
        _answer = Cycles(AnswerMilliseconds);
        _carrier = new InfraredCarrier(machine.CyclesPerSecond);
        _carrier.Changed += OwnLightChanged;
        machine.InfraredLedChanged = _carrier.Change;
        machine.InfraredReceived = Receives;
        transport.Received += Arrive;
        SendHello();
    }

    /// <inheritdoc/>
    public bool AheadOfPeer
    {
        get
        {
            long now = (long)_machine.Cycles;
            TakePackets(now);
            if (!_joined || now <= _peerTime + _offset + _slack)
            {
                return false;
            }
            if (Stopwatch.GetElapsedTime(_peerHeard) > PeerTimeout)
            {
                Leave();
                return false;
            }
            _heldFrames++;
            return true;
        }
    }

    /// <inheritdoc/>
    public void Poll()
    {
        long now = (long)_machine.Cycles;
        TakePackets(now);
        if (_joined)
        {
            SendLight((ulong)now);
            Play(now);
        }
        else
        {
            _carrier.Advance((ulong)now);
            _outgoing.Clear();
            RepeatHello();
        }
    }

    /// <inheritdoc/>
    public LinkPortStatistics TakeStatistics()
    {
        var statistics = new LinkPortStatistics(_sentChanges, _receivedChanges, _lateChanges,
            _longestLate * 1000.0 / _machine.CyclesPerSecond, _heldFrames, Stopwatch.GetElapsedTime(0, _waited).TotalMilliseconds);
        _sentChanges = 0;
        _receivedChanges = 0;
        _lateChanges = 0;
        _longestLate = 0;
        _heldFrames = 0;
        _waited = 0;
        return statistics;
    }

    /// <summary>Disconnects the LED and receiver; the other device soon continues in the dark.</summary>
    public void Dispose()
    {
        _machine.InfraredLedChanged = null;
        _machine.InfraredReceived = null;
        _transport.Received -= Arrive;
    }

    private long Cycles(int milliseconds) => (long)_machine.CyclesPerSecond * milliseconds / 1000;

    // The program reads its receiver.
    private bool Receives(ulong time)
    {
        long now = (long)time;
        if (!_arrived.IsEmpty)
        {
            TakePackets(now);
        }
        if (MustWait(now))
        {
            WaitForPeer(now);
        }
        Play(now);
        _lastRead = now;
        return _lit;
    }

    private void OwnLightChanged(ulong time, bool lit)
    {
        _changes++;
        if ((long)time > _ownLight + _pause)
        {
            // What the other device sent before it saw this light says nothing about its answer.
            _mustBeSeen = _changes;
            _asked = (long)time > Arrival(_peerLight) + _answer;
        }
        else if (lit)
        {
            // An answer is a single flash; this is a message, whatever came before it.
            _asked = true;
        }
        _ownLight = (long)time;
        _outgoing.Add((time, lit));
    }

    // Whether the receiver's state at this time depends on what the other device has yet to tell.
    private bool MustWait(long now)
    {
        if (!_joined)
        {
            return false;
        }
        bool known = now <= Arrival(_peerTime);
        long peerLight = Arrival(_peerLight);
        if (peerLight >= _ownLight)
        {
            // A device waiting for an answer has finished sending.
            return !known && !_peerWaits && (_peerLit || now < peerLight + _pause);
        }
        if (!ExpectsAnswer(now))
        {
            return false;
        }
        // Two devices that asked at once have not heard each other.
        return _seen < _mustBeSeen || (!known && !_peerWaits);
    }

    private bool ExpectsAnswer(long now) => _asked && now < _ownLight + _answer;

    private long Arrival(long peerTime) => peerTime + _offset + _delay;

    private void WaitForPeer(long now)
    {
        long started = Stopwatch.GetTimestamp();
        // The other device may be waiting for this one in the same way.
        SendLight((ulong)now, waits: Arrival(_peerLight) < _ownLight);
        while (MustWait(now))
        {
            TimeSpan left = PeerTimeout - Stopwatch.GetElapsedTime(started);
            if (left <= TimeSpan.Zero || !WaitForPackets(left))
            {
                Leave();
                break;
            }
            TakePackets(now);
        }
        _waited += Stopwatch.GetTimestamp() - started;
    }

    // Returns false when this host cannot wait.
    private bool WaitForPackets(TimeSpan longest)
    {
        if (_transport is IWaitingLinkTransport waiting)
        {
            return waiting.WaitForPackets(longest);
        }
        _arrival.WaitOne(longest);
        return true;
    }

    // Brings the receiver up to the present.
    private void Play(long now)
    {
        while (_incoming.TryPeek(out (long Time, bool Lit) change) && Arrival(change.Time) <= now)
        {
            _lit = _incoming.Dequeue().Lit;
        }
    }

    private void Arrive(byte[] packet)
    {
        _arrived.Enqueue(packet);
        _arrival.Set();
    }
}
