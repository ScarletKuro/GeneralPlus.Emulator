// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Interface;

namespace GeneralPlus.Mobile;

internal sealed partial class AndroidEmulatorHost
{
    private NativeDeviceMotion? _deviceMotion;
    private bool _motionEnabled;
    private bool _motionForeground = true;
    private bool _motionPaused;

    public Task<DeviceMotionStatus> SetDeviceMotionEnabledAsync(bool enabled, bool requestPermission = false)
    {
        return MainThread.InvokeOnMainThreadAsync(() =>
        {
            _motionEnabled = enabled;
            return RefreshMotionSensors() ? DeviceMotionStatus.Enabled : DeviceMotionStatus.Unavailable;
        });
    }

    public void SetMotionForeground(bool foreground)
    {
        _motionForeground = foreground;
        RefreshMotionSensors();
    }

    private void SetMotionPaused(bool paused)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            _motionPaused = paused;
            RefreshMotionSensors();
        });
    }

    private bool RefreshMotionSensors()
    {
        _deviceMotion ??= new NativeDeviceMotion(activity => Post(() =>
        {
            if (_session?.Controls.Definition.MotionContact is not null == true)
            {
                _session.Inputs.SetMotionActivity(activity);
            }
        }));
        return _deviceMotion.Enable(_motionEnabled && _motionForeground && !_motionPaused);
    }
}
