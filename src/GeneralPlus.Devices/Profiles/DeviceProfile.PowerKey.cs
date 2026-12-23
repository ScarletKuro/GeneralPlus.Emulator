// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

public sealed partial class DeviceProfile
{
    /// <summary>
    /// The signals of every button and direction wired to the power key. Several may share it, as on
    /// a device that more than one contact switches on; the key is held until the last one is released.
    /// </summary>
    internal IEnumerable<InputSignal[]> PowerKeyInputs()
    {
        return Buttons.Values
            .Concat(Directions.Values)
            .Concat(Finger?.Directions.Values ?? Enumerable.Empty<InputSignal[]>())
            .Concat(Flip is null ? [] : [Flip.Press])
            .Where(signals => signals.Any(signal => signal.Type == "powerKey"));
    }
}
