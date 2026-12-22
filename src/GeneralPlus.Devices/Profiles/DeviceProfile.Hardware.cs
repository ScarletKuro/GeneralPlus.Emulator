// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;
using System.Text;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Devices.Profiles;

public sealed partial class DeviceProfile
{
    /// <summary>
    /// Whether <paramref name="other"/> describes the same display, storage,
    /// motion sensor and port defaults, so switching to it needs no firmware
    /// restart.
    /// </summary>
    /// <param name="other">The profile to compare with.</param>
    /// <returns><see langword="true"/> when only input wiring differs.</returns>
    public bool HasSameHardware(DeviceProfile other)
    {
        return HardwareIdentity == other.HardwareIdentity;
    }

    /// <summary>
    /// A stable, non-zero hash of the board configuration: the display
    /// controller (an external LCD with its bus width and panel size, and the sync pin),
    /// flash chip, motion sensor, card chip select, port defaults and EEPROM wiring. Hosts compare it
    /// to decide whether switching profiles requires a firmware restart. Display rotation is also
    /// included to preserve the identities recorded by release 3.4.0, although it only
    /// affects presentation. Recorded in checkpoints as the machine's
    /// <see cref="IMachine.BoardIdentity"/>.
    /// </summary>
    public ulong HardwareIdentity => _hardwareIdentity ??= ComputeHardwareIdentity();

    private ulong? _hardwareIdentity;

    private ulong ComputeHardwareIdentity()
    {
        // Records print every property, nested records included, in a fixed format. The
        // display is written out as release 3.4.0 printed its record, so saves from that
        // release keep resuming; later display settings must not join this text.
        // Later parts join it only when a board has them, which keeps other identities.
        // The chip family is checked separately by CanSwitchTo.
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture,
            $"DisplayProfile {{ Width = {Display.Width}, Height = {Display.Height}, ExternalLcd = {Display.ExternalLcd}, Rotation = {Display.Rotation}, LcdBusWidth = {Display.LcdBusWidth}, SyncPin = {Display.SyncPin} }}");
        text.Append('|').Append(Flash).Append('|').Append(Motion).Append('|')
            .Append(CardSlot?.ChipSelect);
        foreach ((string port, ushort value) in PortDefaults.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            text.Append('|').Append(port).Append('=').Append(value);
        }
        if (Eeprom is not null)
        {
            text.Append('|').Append(Eeprom);
        }
        ulong hash = PersistenceHash.Compute(Encoding.UTF8.GetBytes(text.ToString()));
        return hash == 0 ? 1 : hash;
    }

    /// <summary>
    /// Whether a machine restored from a checkpoint ran on this profile's
    /// hardware, so it can resume instead of restarting firmware: the recorded
    /// board identity must match, or for checkpoints without one, the display
    /// dimensions, display controller and motion-sensor presence.
    /// </summary>
    /// <param name="machine">The restored machine.</param>
    /// <returns><see langword="true"/> when the restored hardware is compatible.</returns>
    public bool MatchesCheckpointHardware(IMachine machine)
    {
        if (machine.BoardIdentity != 0)
        {
            return machine.BoardIdentity == HardwareIdentity;
        }
        return machine is Gpl951xx chip && chip.UsesExternalLcd == Display.ExternalLcd
            && (!Display.ExternalLcd || (chip.LcdBusWidth == Display.LcdBusWidth
                && chip.PanelWidth == Display.Width && chip.PanelHeight == Display.Height))
            && (chip.MotionSensor is not null) == (Motion is not null);
    }
}
