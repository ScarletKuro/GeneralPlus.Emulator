// SPDX-License-Identifier: GPL-2.0-or-later
using Android.Content.PM;
using GeneralPlus.Devices;
using GeneralPlus.Hosting;

namespace GeneralPlus.Mobile;

internal sealed partial class AndroidEmulatorHost
{
    private NativeDeviceMotion? _deviceMotion;
    private DeviceMotionUse _motionUse;
    // Emulation thread only.
    private bool _turnedOver;
    private bool _motionForeground = true;
    private bool _motionPaused;

    public override Task<DeviceMotionStatus> SetDeviceMotionAsync(DeviceMotionUse use, bool requestPermission = false)
    {
        return MainThread.InvokeOnMainThreadAsync(() =>
        {
            if (_motionUse == DeviceMotionUse.Follow || use == DeviceMotionUse.Follow)
            {
                // The way the phone is held next counts as straight, and the picture must not turn with it.
                SendInput(new InputCommand(InputActions.MotionPhone, 0));
                if (Platform.CurrentActivity is { } activity)
                {
                    activity.RequestedOrientation = use == DeviceMotionUse.Follow ? ScreenOrientation.Locked : ScreenOrientation.Unspecified;
                }
            }
            _motionUse = use;
            // While paused or behind another window, such as the file picker, the sensors rest
            // and start again later: that is still on.
            bool running = RefreshMotionSensors();
            bool resting = _motionPaused || !_motionForeground;
            return use != DeviceMotionUse.None && (running || (resting && NativeDeviceMotion.CanServe(use)))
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
        }), reading => Post(() =>
        {
            if (Session?.Controls.Motion is not null)
            {
                Session.Inputs.FollowPhone(reading);
                ReportTurnedOver();
            }
        }));
        return _deviceMotion.Enable(_motionForeground && !_motionPaused ? _motionUse : DeviceMotionUse.None);
    }

    public override void SendInput(InputCommand command)
    {
        base.SendInput(command);
        if (command.Action == InputActions.MotionPhone)
        {
            Post(ReportTurnedOver);
        }
    }

    private void ReportTurnedOver()
    {
        bool turnedOver = Session?.Inputs.TurnedOver ?? false;
        if (turnedOver != _turnedOver)
        {
            _turnedOver = turnedOver;
            _surface.SetTurnedOver(turnedOver);
            Events?.OnTurnedOver(turnedOver);
        }
    }
}
