// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Hosting;

namespace GeneralPlus.Mobile;

internal sealed partial class AndroidEmulatorHost
{
    private NativeDeviceMotion? _deviceMotion;
    private bool _motionEnabled;
    private bool _motionForeground = true;
    private bool _motionPaused;

    public override Task<DeviceMotionStatus> SetDeviceMotionEnabledAsync(bool enabled, bool requestPermission = false)
    {
        return MainThread.InvokeOnMainThreadAsync(() =>
        {
            _motionEnabled = enabled;
            // While paused or behind another window, such as the file picker, the sensors rest
            // and start again later: that is still on.
            bool running = RefreshMotionSensors();
            bool resting = _motionPaused || !_motionForeground;
            return enabled && (running || resting && NativeDeviceMotion.Supported)
                ? DeviceMotionStatus.Enabled : DeviceMotionStatus.Unavailable;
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
            if (Session?.Controls.MotionContact is not null)
            {
                Session.Inputs.SetMotionActivity(activity);
            }
        }));
        return _deviceMotion.Enable(_motionEnabled && _motionForeground && !_motionPaused);
    }
}
