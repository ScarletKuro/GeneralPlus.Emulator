// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using System.Numerics;
using GeneralPlus.Devices;
using GeneralPlus.Hosting;

namespace GeneralPlus.Mobile;

/// <summary>Phone gyroscope and accelerometer readings, independent of WebView sensor support.</summary>
/// <param name="send">Receives how strongly the phone moves, for <see cref="DeviceMotionUse.Shake"/>.</param>
/// <param name="sendReading">Receives every reading, for <see cref="DeviceMotionUse.Follow"/>.</param>
internal sealed class NativeDeviceMotion(Action<int> send, Action<PhoneMotion> sendReading)
{
    private readonly Lock _gate = new();
    private Timer? _timer;
    private Vector3? _gravity;
    private double _rotation;
    private double _acceleration;
    private long _rotationAt;
    private long _accelerationAt;
    private bool _gyro;
    private bool _accelerometer;
    private int _last = -1;
    private bool _following;
    private Vector3 _turning;
    // How the picture stands on the phone, whose sensors report along its own sides.
    private Quaternion _toScreen = Quaternion.Identity;

    /// <summary>Whether the phone has a sensor that shows movement.</summary>
    public static bool CanServe(DeviceMotionUse use)
    {
        return use switch
        {
            DeviceMotionUse.Follow => Accelerometer.Default.IsSupported,
            DeviceMotionUse.Shake => Gyroscope.Default.IsSupported || Accelerometer.Default.IsSupported,
            _ => false
        };
    }

    public bool Enable(DeviceMotionUse use)
    {
        Stop();
        if (!CanServe(use))
        {
            return false;
        }
        if (use == DeviceMotionUse.Follow)
        {
            float quarters = DeviceDisplay.Current.MainDisplayInfo.Rotation switch
            {
                DisplayRotation.Rotation90 => 1,
                DisplayRotation.Rotation180 => 2,
                DisplayRotation.Rotation270 => 3,
                _ => 0
            };
            _toScreen = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, quarters * MathF.PI / 2);
            _following = true;
        }
        try
        {
            if (Gyroscope.Default.IsSupported)
            {
                Gyroscope.Default.ReadingChanged += RotationChanged;
                Gyroscope.Default.Start(SensorSpeed.Game);
                _gyro = true;
            }
        }
        catch (Exception exception) when (exception is FeatureNotSupportedException or InvalidOperationException
            or UnauthorizedAccessException or Java.Lang.SecurityException)
        {
            Gyroscope.Default.ReadingChanged -= RotationChanged;
        }
        try
        {
            if (Accelerometer.Default.IsSupported)
            {
                Accelerometer.Default.ReadingChanged += AccelerationChanged;
                Accelerometer.Default.Start(SensorSpeed.Game);
                _accelerometer = true;
            }
        }
        catch (Exception exception) when (exception is FeatureNotSupportedException or InvalidOperationException
            or UnauthorizedAccessException or Java.Lang.SecurityException)
        {
            Accelerometer.Default.ReadingChanged -= AccelerationChanged;
        }
        if (_following)
        {
            return _accelerometer;
        }
        if (_gyro || _accelerometer)
        {
            _timer = new Timer(Sample, null, 0, 50);
            return true;
        }
        return false;
    }

    private void RotationChanged(object? sender, GyroscopeChangedEventArgs args)
    {
        lock (_gate)
        {
            _turning = args.Reading.AngularVelocity * (180 / MathF.PI);
            _rotation = _turning.Length();
            _rotationAt = Stopwatch.GetTimestamp();
        }
    }

    private void AccelerationChanged(object? sender, AccelerometerChangedEventArgs args)
    {
        lock (_gate)
        {
            Vector3 reading = args.Reading.Acceleration;
            if (_following)
            {
                Follow(reading);
                return;
            }
            _gravity = _gravity is { } previous ? (previous * .8f) + (reading * .2f) : reading;
            _acceleration = Vector3.Distance(reading, _gravity.Value) * 9.80665;
            _accelerationAt = Stopwatch.GetTimestamp();
        }
    }

    private void Follow(Vector3 acceleration)
    {
        long now = Stopwatch.GetTimestamp();
        double elapsed = _accelerationAt == 0 ? 0 : Stopwatch.GetElapsedTime(_accelerationAt, now).TotalMilliseconds;
        _accelerationAt = now;
        bool turning = _rotationAt != 0 && Stopwatch.GetElapsedTime(_rotationAt, now).TotalMilliseconds < 300;
        Vector3 felt = Vector3.Transform(acceleration, _toScreen) * 1000;
        Vector3 around = turning ? Vector3.Transform(_turning, _toScreen) : Vector3.Zero;
        sendReading(new PhoneMotion((int)felt.X, (int)felt.Y, (int)felt.Z, (int)around.X, (int)around.Y, (int)around.Z,
            (int)Math.Min(elapsed, 1000)));
    }

    private void Sample(object? state)
    {
        lock (_gate)
        {
            if (_timer is null)
            {
                return;
            }
            double rotation = Stopwatch.GetElapsedTime(_rotationAt).TotalMilliseconds < 300 ? _rotation : 0;
            double acceleration = Stopwatch.GetElapsedTime(_accelerationAt).TotalMilliseconds < 300 ? _acceleration : 0;
            int activity = MotionActivity.Measure(rotation, acceleration);
            if (activity != _last)
            {
                _last = activity;
                send(activity);
            }
        }
    }

    private void Stop()
    {
        lock (_gate)
        {
            _timer?.Dispose();
            _timer = null;
            _gravity = null;
            _rotationAt = 0;
            _accelerationAt = 0;
            _last = 0;
            _following = false;
            send(0);
        }
        if (_gyro)
        {
            Gyroscope.Default.ReadingChanged -= RotationChanged;
            Gyroscope.Default.Stop();
            _gyro = false;
        }
        if (_accelerometer)
        {
            Accelerometer.Default.ReadingChanged -= AccelerationChanged;
            Accelerometer.Default.Stop();
            _accelerometer = false;
        }
    }
}
