// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.External;

/// <summary>The motion sensors a board can carry.</summary>
public enum MotionSensorModel
{
    /// <summary>Senodia SH3001 accelerometer and gyroscope.</summary>
    Sh3001,
    /// <summary>MiraMEMS DA217 accelerometer.</summary>
    Da217,
    /// <summary>STMicroelectronics LIS3DH accelerometer, or a part with its registers.</summary>
    Lis3dh
}
