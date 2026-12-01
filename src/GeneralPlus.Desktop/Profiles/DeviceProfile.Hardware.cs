// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Hardware;

namespace GeneralPlus.Desktop;

internal sealed partial class DeviceProfile
{
    public bool HasSameHardware(DeviceProfile other)
    {
        return CpuTiming == other.CpuTiming && Display == other.Display && Flash == other.Flash && Motion == other.Motion
            && PortDefaults.Count == other.PortDefaults.Count
            && PortDefaults.All(pair => other.PortDefaults.TryGetValue(pair.Key, out ushort value) && value == pair.Value);
    }

    public bool MatchesCheckpointHardware(Gpl951xx machine)
    {
        return machine.PixelWidth == Display.Width && machine.PixelHeight == Display.Height
            && machine.UsesExternalLcd == Display.ExternalLcd
            && (machine.MotionSensor is not null) == (Motion is not null);
    }
}
