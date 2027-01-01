// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>A gear lever that stays at the notch it was moved to.</summary>
public sealed class GearLeverProfile
{
    /// <summary>How many notches a lever has.</summary>
    public const int NotchCount = 3;

    /// <summary>The notches from top to bottom; exactly one closes no contact.</summary>
    public GearNotchProfile[] Notches { get; init; } = [];

    /// <summary>The notch the lever stands at when the device starts: the one that closes no contact.</summary>
    internal int Start => Array.FindIndex(Notches, notch => notch.Signals.Length == 0);

    internal void Validate()
    {
        if (Notches is not { Length: NotchCount } || Notches.Any(notch => notch is not { Signals: not null } || string.IsNullOrWhiteSpace(notch.Name))
            || Notches.Count(notch => notch.Signals.Length == 0) != 1)
        {
            throw new InvalidDataException("A gear lever needs three named notches, of which exactly one closes no contact.");
        }
        foreach (GearNotchProfile notch in Notches.Where(notch => notch.Signals.Length != 0))
        {
            DeviceProfile.ValidateSignals(notch.Signals);
            if (notch.Signals.Any(signal => signal.Type != "gpio"))
            {
                throw new InvalidDataException("A gear lever closes GPIO contacts only.");
            }
        }
    }
}
