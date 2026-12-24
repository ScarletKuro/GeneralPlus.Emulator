// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Hosting;

namespace GeneralPlus.Interface;

public partial class EmulatorApp
{
    private bool _deviceMotionFailed;

    private string DeviceMotionHint => Client.DeviceMotion switch
    {
        DeviceMotionStatus.Enabled when Client.Controls?.Motion is not null =>
            "The device moves with your phone. If the picture turns too, lock your phone's screen rotation.",
        DeviceMotionStatus.Enabled => "Shake your phone to shake the device. The Shake button works too.",
        DeviceMotionStatus.PermissionRequired => "Your browser asks for permission again: turn this on, or tap Shake.",
        _ when _deviceMotionFailed => "No motion sensor answered, or access to it was refused.",
        _ when Client.Controls?.Motion is not null => "Move your phone instead of using the on-screen motion controls.",
        _ => "Shake your phone instead of holding the Shake button."
    };

    // Remembered, so that the next game that can be shaken starts with it.
    private async Task SetDeviceMotionAsync(bool enabled)
    {
        await Client.SetDeviceMotionAsync(enabled);
        _deviceMotionFailed = enabled && !Client.UseDeviceMotion;
        await StoreSettingAsync(DeviceMotionSetting, Client.UseDeviceMotion ? "true" : "false");
    }
}
