// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Hardware;

namespace GeneralPlus.Devices.Profiles;

public sealed partial class DeviceProfile
{
    /// <summary>
    /// Whether <paramref name="other"/> describes the same display, flash chip,
    /// motion sensor and port defaults, so switching to it needs no firmware
    /// restart.
    /// </summary>
    /// <param name="other">The profile to compare with.</param>
    /// <returns><see langword="true"/> when only input wiring differs.</returns>
    public bool HasSameHardware(DeviceProfile other)
    {
        return Display == other.Display && Flash == other.Flash && Motion == other.Motion
            && CardSlot?.ChipSelect == other.CardSlot?.ChipSelect
            && PortDefaults.Count == other.PortDefaults.Count
            && PortDefaults.All(pair => other.PortDefaults.TryGetValue(pair.Key, out ushort value) && value == pair.Value);
    }

    /// <summary>
    /// Whether a machine restored from a checkpoint has this profile's display
    /// dimensions, display controller and motion-sensor presence, so it can
    /// resume instead of restarting firmware.
    /// </summary>
    /// <param name="machine">The restored machine.</param>
    /// <returns><see langword="true"/> when the restored hardware is compatible.</returns>
    public bool MatchesCheckpointHardware(Gpl951xx machine)
    {
        return machine.PixelWidth == Display.Width && machine.PixelHeight == Display.Height
            && machine.UsesExternalLcd == Display.ExternalLcd
            && (!Display.ExternalLcd || machine.LcdBusWidth == Display.LcdBusWidth)
            && (machine.MotionSensor is not null) == (Motion is not null);
    }
}
