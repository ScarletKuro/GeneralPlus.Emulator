// SPDX-License-Identifier: GPL-2.0-or-later
using Android.Bluetooth;
using Android.Bluetooth.LE;
using Android.OS;
using GeneralPlus.Interface;

namespace GeneralPlus.Mobile;

internal sealed partial class BleLinkTransport
{
    private BluetoothGattServer? _server;
    private BluetoothGattCharacteristic? _hostData;
    private BluetoothDevice? _guest;
    private Advertising? _advertising;

    private void StartHosting(BluetoothManager manager)
    {
        _server = manager.OpenGattServer(_context, new ServerEvents(this))
            ?? throw new EmulatorHostException("Bluetooth could not start hosting.");
        _hostData = new BluetoothGattCharacteristic(DataId,
            GattProperty.WriteNoResponse | GattProperty.Notify, GattPermission.Write);
        _hostData.AddDescriptor(new BluetoothGattDescriptor(ClientConfigurationId,
            GattDescriptorPermission.Read | GattDescriptorPermission.Write));
        var service = new BluetoothGattService(ServiceId, GattServiceType.Primary);
        service.AddCharacteristic(_hostData);
        // Advertising starts once the service is in place (ServerEvents.OnServiceAdded).
        _server.AddService(service);
        _status(new LinkStatus(LinkState.Hosting, "Waiting for the other device to join…"));
    }

    // Runs from the service-added callback, which can arrive after the link was
    // closed: starting and stopping advertising share the lock, so a closed link
    // never starts advertising.
    private void Advertise()
    {
        lock (_gate)
        {
            if (!_disposed && _server is not null && _advertising is null)
            {
                StartAdvertising();
            }
        }
    }

    private void Readvertise()
    {
        lock (_gate)
        {
            if (!_disposed && _server is not null && _guest is null)
            {
                StopAdvertising();
                StartAdvertising();
            }
        }
    }

    private void StartAdvertising()
    {
        BluetoothLeAdvertiser? advertiser = _adapter.BluetoothLeAdvertiser;
        if (advertiser is null)
        {
            Lost("This phone cannot host a Bluetooth link; join from it instead.");
            return;
        }
        AdvertiseSettings? settings = new AdvertiseSettings.Builder()
            .SetAdvertiseMode(AdvertiseMode.LowLatency)!
            .SetConnectable(true)!
            .SetTxPowerLevel(AdvertiseTx.PowerHigh)!
            .Build();
        AdvertiseData? data = new AdvertiseData.Builder()
            .AddServiceUuid(new ParcelUuid(ServiceId))!
            .SetIncludeDeviceName(false)!
            .Build();
        _advertising = new Advertising(this);
        advertiser.StartAdvertising(settings, data, _advertising);
    }

    private void StopAdvertising()
    {
        lock (_gate)
        {
            if (_advertising is { } advertising)
            {
                _advertising = null;
                _adapter.BluetoothLeAdvertiser?.StopAdvertising(advertising);
            }
        }
    }

    private void StopHosting()
    {
        StopAdvertising();
        if (_server is { } server)
        {
            if (_guest is { } guest)
            {
                server.CancelConnection(guest);
            }
            server.Close();
        }
    }

    private bool Notify(byte[] chunk)
    {
        if (_server is not { } server || _hostData is not { } data || _guest is not { } guest)
        {
            return false;
        }
        if (OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            return server.NotifyCharacteristicChanged(guest, data, false, chunk) == (int)CurrentBluetoothStatusCodes.Success;
        }
        data.SetValue(chunk);
        return server.NotifyCharacteristicChanged(guest, data, false);
    }

    /// <summary>GATT server callbacks: the guest connecting, subscribing and writing.</summary>
    private sealed class ServerEvents(BleLinkTransport owner) : BluetoothGattServerCallback
    {
        private const int DefaultMtu = 23;

        private readonly Dictionary<string, int> _mtus = [];

        private static bool IsLinkData(BluetoothGattCharacteristic? characteristic)
        {
            return DataId.Equals(characteristic?.Uuid);
        }

        public override void OnServiceAdded(GattStatus status, BluetoothGattService? service)
        {
            if (status == GattStatus.Success)
            {
                owner.Advertise();
            }
            else
            {
                owner.Lost("Bluetooth could not start hosting.");
            }
        }

        public override void OnConnectionStateChange(BluetoothDevice? device, ProfileState status, ProfileState newState)
        {
            // Every Bluetooth LE connection of the phone reports here, including unrelated ones such as a watch,
            // so a device becomes the guest only by subscribing to the link characteristic.
            Log($"host: {device?.Address} {newState}, status {(int)status}");
            if (newState == ProfileState.Connected && owner._guest is null)
            {
                // A connection ends connectable advertising; until the guest has
                // subscribed, keep advertising so it can still find this device.
                owner.Readvertise();
            }
            if (newState != ProfileState.Disconnected || device?.Address is not { } address)
            {
                return;
            }
            _mtus.Remove(address);
            if (device.Equals(owner._guest))
            {
                owner._guest = null;
                owner.Lost($"The other device left the link (status {(int)status}).");
            }
        }

        public override void OnMtuChanged(BluetoothDevice? device, int mtu)
        {
            if (device?.Address is not { } address)
            {
                return;
            }
            _mtus[address] = mtu;
            if (device.Equals(owner._guest))
            {
                owner.SetMtu(mtu);
            }
        }

        public override void OnDescriptorWriteRequest(BluetoothDevice? device, int requestId, BluetoothGattDescriptor? descriptor,
            bool preparedWrite, bool responseNeeded, int offset, byte[]? value)
        {
            if (responseNeeded && device is not null)
            {
                owner._server?.SendResponse(device, requestId, GattStatus.Success, offset, value ?? []);
            }
            bool subscribes = value is { Length: > 0 } && (value[0] & 1) != 0;
            if (device?.Address is not { } address || !subscribes || !IsLinkData(descriptor?.Characteristic)
                || !ClientConfigurationId.Equals(descriptor?.Uuid))
            {
                return;
            }
            if (owner._guest is null)
            {
                owner._guest = device;
                owner.StopAdvertising();
            }
            else if (!device.Equals(owner._guest))
            {
                Log($"host: ignored a second guest {address}");
                return;
            }
            owner.Open(_mtus.GetValueOrDefault(address, DefaultMtu));
        }

        public override void OnCharacteristicWriteRequest(BluetoothDevice? device, int requestId,
            BluetoothGattCharacteristic? characteristic, bool preparedWrite, bool responseNeeded, int offset, byte[]? value)
        {
            if (responseNeeded && device is not null)
            {
                owner._server?.SendResponse(device, requestId, GattStatus.Success, offset, []);
            }
            if (value is { Length: > 0 } && IsLinkData(characteristic) && device is not null && device.Equals(owner._guest))
            {
                owner.Arrived(value);
            }
        }

        public override void OnNotificationSent(BluetoothDevice? device, GattStatus status)
        {
            owner.Written();
        }
    }

    /// <summary>Advertising results: a failure ends hosting.</summary>
    private sealed class Advertising(BleLinkTransport owner) : AdvertiseCallback
    {
        public override void OnStartFailure(AdvertiseFailure errorCode)
        {
            Log($"advertising failed: {errorCode}");
            owner.Lost($"Bluetooth could not advertise ({errorCode}).");
        }
    }
}
