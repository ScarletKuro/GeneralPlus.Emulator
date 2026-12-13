// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Interface;

/// <summary>Availability of the host's physical movement sensors.</summary>
public enum DeviceMotionStatus
{
    /// <summary>No usable readings; manual controls remain available.</summary>
    Unavailable,
    /// <summary>A user gesture is required to request sensor access.</summary>
    PermissionRequired,
    /// <summary>The host is supplying live movement readings.</summary>
    Enabled
}
