// SPDX-License-Identifier: GPL-2.0-or-later
using Android.Bluetooth;
using Android.Content;
using GeneralPlus.Devices;
using GeneralPlus.Interface;
using Java.Util;

namespace GeneralPlus.Mobile;

/// <summary>
/// A device link between two phones over Bluetooth LE: one hosts a GATT
/// service and advertises it, the other scans for it and connects.
/// </summary>
/// <remarks>
/// Packets travel as one byte stream per direction, each packet prefixed with
/// its 16-bit length, cut into writes of the negotiated MTU. One GATT
/// operation is in flight at a time and the next starts when it completes, so
/// nothing is dropped; small packets share a write. The joiner writes to the
/// characteristic and the host notifies through it. Callbacks arrive on
/// Bluetooth threads; <see cref="Received"/> is raised on them.
/// </remarks>
internal sealed partial class BleLinkTransport : ILinkTransport, IDisposable
{
    private static readonly UUID ServiceId = UUID.FromString("8c4e2d10-6b5a-4f0e-9a37-3e1d7c5b9a01")!;
    private static readonly UUID DataId = UUID.FromString("8c4e2d11-6b5a-4f0e-9a37-3e1d7c5b9a01")!;
    private static readonly UUID ClientConfigurationId = UUID.FromString("00002902-0000-1000-8000-00805f9b34fb")!;
    private const int RequestedMtu = 517;
    // ATT write and notification headers take three bytes of the MTU.
    private const int AttributeHeader = 3;

    private readonly Context _context;
    private readonly BluetoothAdapter _adapter;
    private readonly Action<LinkStatus> _status;
    private readonly Lock _gate = new();
    private readonly List<byte> _outgoing = [];
    private readonly List<byte> _incoming = [];
    private int _payload = 23 - AttributeHeader;
    private bool _ready;
    private bool _writing;
    private bool _disposed;
    private int _failedWrites;

    private BleLinkTransport(Context context, BluetoothAdapter adapter, Action<LinkStatus> status)
    {
        _context = context;
        _adapter = adapter;
        _status = status;
    }

    public event Action<byte[]>? Received;

    /// <summary>Whether the link is open and packets reach the other device.</summary>
    public bool Connected
    {
        get
        {
            lock (_gate)
            {
                return _ready;
            }
        }
    }

    /// <summary>Starts hosting or joining; progress arrives through <paramref name="status"/>.</summary>
    /// <exception cref="EmulatorHostException">Bluetooth is unavailable or off.</exception>
    public static BleLinkTransport Start(Context context, bool host, Action<LinkStatus> status)
    {
        var manager = context.GetSystemService(Context.BluetoothService) as BluetoothManager;
        BluetoothAdapter adapter = manager?.Adapter ?? throw new EmulatorHostException("This phone has no Bluetooth.");
        if (!adapter.IsEnabled)
        {
            throw new EmulatorHostException("Turn Bluetooth on to link.");
        }
        var transport = new BleLinkTransport(context, adapter, status);
        if (host)
        {
            transport.StartHosting(manager);
        }
        else
        {
            transport.StartJoining();
        }
        return transport;
    }

    public void Send(byte[] packet)
    {
        lock (_gate)
        {
            if (!_ready || packet.Length > ushort.MaxValue)
            {
                return;
            }
            _outgoing.Add((byte)packet.Length);
            _outgoing.Add((byte)(packet.Length >> 8));
            _outgoing.AddRange(packet);
            SendNext();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            _ready = false;
            _outgoing.Clear();
        }
        StopHosting();
        StopJoining();
    }

    // Called with _gate held: start the next write if none is in flight.
    private void SendNext()
    {
        if (!_ready || _writing || _outgoing.Count == 0)
        {
            return;
        }
        int length = Math.Min(_payload, _outgoing.Count);
        byte[] chunk = _outgoing.GetRange(0, length).ToArray();
        if (Write(chunk))
        {
            _outgoing.RemoveRange(0, length);
            _writing = true;
        }
        else if (_failedWrites++ % 100 == 0)
        {
            Log($"write refused ({_failedWrites} so far, {_outgoing.Count} bytes queued)");
        }
    }

    // A write or notification completed: send what has queued meanwhile.
    private void Written()
    {
        lock (_gate)
        {
            _writing = false;
            SendNext();
        }
    }

    // Bytes from the other device: emit every complete packet.
    private void Arrived(byte[] chunk)
    {
        var packets = new List<byte[]>();
        lock (_gate)
        {
            _incoming.AddRange(chunk);
            while (_incoming.Count >= 2)
            {
                int length = _incoming[0] | _incoming[1] << 8;
                if (_incoming.Count < 2 + length)
                {
                    break;
                }
                packets.Add(_incoming.GetRange(2, length).ToArray());
                _incoming.RemoveRange(0, 2 + length);
            }
        }
        foreach (byte[] packet in packets)
        {
            Received?.Invoke(packet);
        }
    }

    // Link events go to logcat under this tag, so a failing link can be diagnosed.
    private const string LogTag = "GeneralPlusLink";

    private static void Log(string message)
    {
        Android.Util.Log.Info(LogTag, message);
    }

    private void Open(int mtu)
    {
        Log($"open: MTU {mtu}");
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }
            _payload = Math.Max(20, mtu - AttributeHeader);
            _ready = true;
            _writing = false;
            _outgoing.Clear();
            _incoming.Clear();
        }
        _status(new LinkStatus(LinkState.Connected, "Linked. Start the game's link on both devices."));
    }

    private void Lost(string message)
    {
        Log($"lost: {message}");
        bool report;
        lock (_gate)
        {
            report = !_disposed;
            _ready = false;
            _writing = false;
        }
        if (report)
        {
            _status(new LinkStatus(LinkState.Failed, message));
        }
    }

    private void SetMtu(int mtu)
    {
        Log($"MTU {mtu}");
        lock (_gate)
        {
            _payload = Math.Max(20, mtu - AttributeHeader);
        }
    }

    private bool Write(byte[] chunk)
    {
        return _server is not null ? Notify(chunk) : WriteToHost(chunk);
    }
}
