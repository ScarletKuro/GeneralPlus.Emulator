// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Hosting;

/// <summary>What the host's motion sensors do for the open device.</summary>
public enum DeviceMotionUse
{
    /// <summary>Nothing; the sensors rest.</summary>
    None,
    /// <summary>How strongly the phone moves works a movement contact.</summary>
    Shake,
    /// <summary>The device's motion sensor feels every movement and which way up the phone is, so the picture must not turn with it.</summary>
    Follow
}
