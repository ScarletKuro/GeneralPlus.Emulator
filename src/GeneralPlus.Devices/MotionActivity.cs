// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices;

/// <summary>Orientation-independent movement intensity from host sensors, in physical units.</summary>
public static class MotionActivity
{
    /// <summary>Rotation in degrees/second and gravity-free acceleration in metres/second squared.</summary>
    public static int Measure(double rotation, double acceleration)
    {
        if (!double.IsFinite(rotation) || !double.IsFinite(acceleration))
        {
            return 0;
        }
        double intensity = Math.Max((Math.Abs(rotation) - 15) / 205, (Math.Abs(acceleration) - 1.2) / 8.8);
        return (int)Math.Round(Math.Clamp(intensity, 0, 1) * 20, MidpointRounding.AwayFromZero) * 50;
    }
}
