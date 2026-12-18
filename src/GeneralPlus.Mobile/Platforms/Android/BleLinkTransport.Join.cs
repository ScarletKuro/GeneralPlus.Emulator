// SPDX-License-Identifier: GPL-2.0-or-later
using Android.Bluetooth;
using Android.Bluetooth.LE;
using Android.OS;
using GeneralPlus.Interface;
using ScanMode = Android.Bluetooth.LE.ScanMode;

namespace GeneralPlus.Mobile;

internal sealed partial class BleLinkTransport
{
    private Scanning? _scanning;
    private BluetoothGatt? _gatt;
    private BluetoothGattCharacteristic? _guestData;
    private int _joinedMtu = 23;

    private void StartJoining()
    {
        BluetoothLeScanner scanner = _adapter.BluetoothLeScanner
            ?? throw new EmulatorHostException("Bluetooth could not start looking for the other device.");
        ScanFilter? filter = new ScanFilter.Builder().SetServiceUuid(new ParcelUuid(ServiceId))!.Build();
        ScanSettings? settings = new ScanSettings.Builder().SetScanMode(ScanMode.LowLatency)!.Build();
        _scanning = new Scanning(this);
        scanner.StartScan([filter!], settings, _scanning);
        _status(new LinkStatus(LinkState.Searching, "Looking for a hosting device…"));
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
        _status(new LinkStatus(LinkState.Searching, "Found a hosting device; connecting…"));
        // Deprecated in API 37 but still working there; its replacement
        // (BluetoothGattConnectionSettings) only exists from API 37.
#pragma warning disable CA1422
        _gatt = device.ConnectGatt(_context, false, new ClientEvents(this), BluetoothTransports.Le);
#pragma warning restore CA1422
    }

    private void Subscribe(BluetoothGatt gatt)
    {
        BluetoothGattCharacteristic? data = gatt.GetService(ServiceId)?.GetCharacteristic(DataId);
        BluetoothGattDescriptor? configuration = data?.GetDescriptor(ClientConfigurationId);
        if (data is null || configuration is null)
        {
            Lost("The other device is not hosting a link.");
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
            if (newState == ProfileState.Connected)
            {
                gatt.RequestConnectionPriority(GattConnectionPriority.High);
                // A larger MTU first; services are discovered once it is settled.
                if (!gatt.RequestMtu(RequestedMtu))
                {
                    gatt.DiscoverServices();
                }
            }
            else if (newState == ProfileState.Disconnected)
            {
                owner.Lost(status == GattStatus.Success ? "The other device left the link."
                    : $"The Bluetooth connection was lost (status {(int)status}).");
            }
        }

        public override void OnMtuChanged(BluetoothGatt? gatt, int mtu, GattStatus status)
        {
            Log($"join: MTU {mtu}, status {(int)status}");
            if (status == GattStatus.Success)
            {
                owner._joinedMtu = mtu;
                owner.SetMtu(mtu);
            }
            gatt?.DiscoverServices();
        }

        public override void OnServicesDiscovered(BluetoothGatt? gatt, GattStatus status)
        {
            Log($"join: services discovered, status {(int)status}");
            if (gatt is not null && status == GattStatus.Success)
            {
                owner.Subscribe(gatt);
            }
            else
            {
                owner.Lost("The other device's link could not be read.");
            }
        }

        public override void OnDescriptorWrite(BluetoothGatt? gatt, BluetoothGattDescriptor? descriptor, GattStatus status)
        {
            Log($"join: subscribed, status {(int)status}");
            if (status == GattStatus.Success)
            {
                owner.Open(owner._joinedMtu);
            }
            else
            {
                owner.Lost("The other device did not accept the link.");
            }
        }

        public override void OnCharacteristicWrite(BluetoothGatt? gatt, BluetoothGattCharacteristic? characteristic, GattStatus status)
        {
            if (status != GattStatus.Success)
            {
                Log($"join: write failed, status {(int)status}");
            }
            owner.Written();
        }

        public override void OnCharacteristicChanged(BluetoothGatt gatt, BluetoothGattCharacteristic characteristic, byte[] value)
        {
            owner.Arrived(value);
        }

        // Before Android 13 the value arrives on the characteristic.
        public override void OnCharacteristicChanged(BluetoothGatt? gatt, BluetoothGattCharacteristic? characteristic)
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(33) && characteristic?.GetValue() is { Length: > 0 } value)
            {
                owner.Arrived(value);
            }
        }
    }
}
