// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using System.Numerics;
using GeneralPlus.Devices;

namespace GeneralPlus.Mobile;

/// <summary>Phone gyroscope and accelerometer readings, independent of WebView sensor support.</summary>
internal sealed class NativeDeviceMotion(Action<int> send)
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

    /// <summary>Whether the phone has a sensor that shows movement.</summary>
    public static bool Supported => Gyroscope.Default.IsSupported || Accelerometer.Default.IsSupported;

    public bool Enable(bool enabled)
    {
        Stop();
        if (!enabled)
        {
            return false;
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
            _rotation = args.Reading.AngularVelocity.Length() * 180 / Math.PI;
            _rotationAt = Stopwatch.GetTimestamp();
        }
    }

    private void AccelerationChanged(object? sender, AccelerometerChangedEventArgs args)
    {
        lock (_gate)
        {
            Vector3 reading = args.Reading.Acceleration;
            _gravity = _gravity is { } previous ? previous * .8f + reading * .2f : reading;
            _acceleration = Vector3.Distance(reading, _gravity.Value) * 9.80665;
            _accelerationAt = Stopwatch.GetTimestamp();
        }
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
