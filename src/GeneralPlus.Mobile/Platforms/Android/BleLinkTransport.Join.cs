// SPDX-License-Identifier: GPL-2.0-or-later
using Android.Bluetooth;
using Android.Bluetooth.LE;
using Android.OS;
using GeneralPlus.Hosting;
using ScanMode = Android.Bluetooth.LE.ScanMode;

namespace GeneralPlus.Mobile;

internal sealed partial class BleLinkTransport
{
    private Scanning? _scanning;
    private BluetoothGatt? _gatt;
    private BluetoothGattCharacteristic? _guestData;
    private int _joinedMtu = 23;
    private BluetoothDevice? _hostDevice;
    private int _attempts;

    // A connection whose link has not opened by then is retried: after an app on either
    // side was stopped mid-link, the next connection can hang before the MTU exchange.
    private static readonly TimeSpan OpenTimeout = TimeSpan.FromSeconds(10);
    private const int MaximumAttempts = 3;

    private void StartJoining()
    {
        BluetoothLeScanner scanner = _adapter.BluetoothLeScanner
            ?? throw new EmulatorHostException("Bluetooth could not start looking for the other device.");
        ScanFilter? filter = new ScanFilter.Builder().SetServiceUuid(new ParcelUuid(ServiceId))!.Build();
        ScanSettings? settings = new ScanSettings.Builder().SetScanMode(ScanMode.LowLatency)!.Build();
        _scanning = new Scanning(this);
        scanner.StartScan([filter!], settings, _scanning);
        Report(new LinkStatus(LinkState.Searching, "Looking for the player who invites…"));
    }

    private void StopScanning()
    {
        if (_scanning is { } scanning)
        {
            _scanning = null;
            _adapter.BluetoothLeScanner?.StopScan(scanning);
        }
    }

    private void StopJoining()
    {
        StopScanning();
        if (_gatt is { } gatt)
        {
            _gatt = null;
            gatt.Disconnect();
            gatt.Close();
        }
    }

    private void Connect(BluetoothDevice device)
    {
        if (_gatt is not null)
        {
            return;
        }
        StopScanning();
        _hostDevice = device;
        Report(new LinkStatus(LinkState.Searching, "Found the other player; connecting…"));
        ConnectAttempt();
    }

    private void ConnectAttempt()
    {
        if (_hostDevice is not { } device)
        {
            return;
        }
        int attempt = ++_attempts;
        Log($"join: connecting, attempt {attempt}");
        // Deprecated in API 37 but still working there; its replacement
        // (BluetoothGattConnectionSettings) only exists from API 37.
#pragma warning disable CA1422
        BluetoothGatt? gatt = device.ConnectGatt(_context, false, new ClientEvents(this), BluetoothTransports.Le);
#pragma warning restore CA1422
        lock (_gate)
        {
            if (_disposed)
            {
                gatt?.Close();
                return;
            }
            _gatt = gatt;
        }
        _ = Task.Delay(OpenTimeout).ContinueWith(_ => RetryIfStuck(attempt), TaskScheduler.Default);
    }

    private void RetryIfStuck(int attempt)
    {
        BluetoothGatt gatt;
        // Decided under the lock that Open takes, so the link cannot open on the
        // connection being abandoned.
        lock (_gate)
        {
            if (_ready || _disposed || attempt != _attempts || _gatt is not { } current)
            {
                return;
            }
            gatt = current;
            _gatt = null;
        }
        gatt.Disconnect();
        gatt.Close();
        if (attempt >= MaximumAttempts)
        {
            Lost("The other device did not answer.");
            return;
        }
        Log("join: the link did not open; connecting again");
        ConnectAttempt();
    }

    private void Subscribe(BluetoothGatt gatt)
    {
        BluetoothGattCharacteristic? data = gatt.GetService(ServiceId)?.GetCharacteristic(DataId);
        BluetoothGattDescriptor? configuration = data?.GetDescriptor(ClientConfigurationId);
        if (data is null || configuration is null)
        {
            Lost("The other device is not hosting a link.", gatt);
            return;
        }
        _guestData = data;
        gatt.SetCharacteristicNotification(data, true);
        byte[] enable = [1, 0];
        if (OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            gatt.WriteDescriptor(configuration, enable);
        }
        else
        {
            configuration.SetValue(enable);
            gatt.WriteDescriptor(configuration);
        }
    }

    // Writes without response: two phones tested never completed writes with response
    // while the host was also notifying, so each write timed out and the link dropped.
    private bool WriteToHost(byte[] chunk)
    {
        if (_gatt is not { } gatt || _guestData is not { } data)
        {
            return false;
        }
        if (OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            return gatt.WriteCharacteristic(data, chunk, (int)GattWriteType.NoResponse) == (int)CurrentBluetoothStatusCodes.Success;
        }
        data.WriteType = GattWriteType.NoResponse;
        data.SetValue(chunk);
        return gatt.WriteCharacteristic(data);
    }

    /// <summary>Scan results: the first device advertising the link service is the host.</summary>
    private sealed class Scanning(BleLinkTransport owner) : ScanCallback
    {
        public override void OnScanResult(ScanCallbackType callbackType, ScanResult? result)
        {
            if (result?.Device is { } device)
            {
                owner.Connect(device);
            }
        }

        public override void OnScanFailed(ScanFailure errorCode)
        {
            Log($"scan failed: {errorCode}");
            owner.Lost($"Bluetooth could not look for the other device ({errorCode}).");
        }
    }

    /// <summary>GATT client callbacks: connecting, negotiating, subscribing and data from the host.</summary>
    private sealed class ClientEvents(BleLinkTransport owner) : BluetoothGattCallback
    {
        public override void OnConnectionStateChange(BluetoothGatt? gatt, GattStatus status, ProfileState newState)
        {
            Log($"join: connection {newState}, status {(int)status}");
            if (gatt is null)
            {
                return;
            }
            if (gatt != owner._gatt)
            {
                // A connection the watchdog has already given up on.
                return;
            }
            if (newState == ProfileState.Connected)
            {
                gatt.RequestConnectionPriority(GattConnectionPriority.High);
                // A larger MTU first; services are discovered once it is settled. Asking
                // while the connection is still being set up can go unanswered.
                _ = Task.Delay(500).ContinueWith(_ =>
                {
                    if (gatt == owner._gatt && !gatt.RequestMtu(RequestedMtu))
                    {
                        gatt.DiscoverServices();
                    }
                }, TaskScheduler.Default);
            }
            else if (newState == ProfileState.Disconnected)
            {
                owner.Lost(status == GattStatus.Success ? "The other device left the link."
                    : $"The Bluetooth connection was lost (status {(int)status}).", gatt);
            }
        }

        public override void OnMtuChanged(BluetoothGatt? gatt, int mtu, GattStatus status)
        {
            Log($"join: MTU {mtu}, status {(int)status}");
            if (gatt is null || gatt != owner._gatt)
            {
                return;
            }
            if (status == GattStatus.Success)
            {
                owner._joinedMtu = mtu;
                owner.SetMtu(mtu);
            }
            gatt.DiscoverServices();
        }

        public override void OnServicesDiscovered(BluetoothGatt? gatt, GattStatus status)
        {
            Log($"join: services discovered, status {(int)status}");
            if (gatt is null || gatt != owner._gatt)
            {
                return;
            }
            if (status == GattStatus.Success)
            {
                owner.Subscribe(gatt);
            }
            else
            {
                owner.Lost("The other device's link could not be read.", gatt);
            }
        }

        public override void OnDescriptorWrite(BluetoothGatt? gatt, BluetoothGattDescriptor? descriptor, GattStatus status)
        {
            Log($"join: subscribed, status {(int)status}");
            if (gatt is null || gatt != owner._gatt)
            {
                return;
            }
            if (status == GattStatus.Success)
            {
                owner.Open(owner._joinedMtu, gatt);
            }
            else
            {
                owner.Lost("The other device did not accept the link.", gatt);
            }
        }

        public override void OnCharacteristicWrite(BluetoothGatt? gatt, BluetoothGattCharacteristic? characteristic, GattStatus status)
        {
            if (gatt != owner._gatt)
            {
                return;
            }
            if (status != GattStatus.Success)
            {
                Log($"join: write failed, status {(int)status}");
            }
            owner.Written();
        }

        public override void OnCharacteristicChanged(BluetoothGatt gatt, BluetoothGattCharacteristic characteristic, byte[] value)
        {
            if (gatt != owner._gatt)
            {
                return;
            }
            owner.Arrived(value);
        }

        // Before Android 13 the value arrives on the characteristic.
        public override void OnCharacteristicChanged(BluetoothGatt? gatt, BluetoothGattCharacteristic? characteristic)
        {
            if (gatt == owner._gatt && !OperatingSystem.IsAndroidVersionAtLeast(33)
                && characteristic?.GetValue() is { Length: > 0 } value)
            {
                owner.Arrived(value);
            }
        }
    }
}
