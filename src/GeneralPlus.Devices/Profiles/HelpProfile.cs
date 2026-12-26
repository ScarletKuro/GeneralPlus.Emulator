// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>
/// What a player needs to know about a device, shown by every frontend's help dialog.
/// The frontend adds each control's name and key, so the texts need not mention keys.
/// </summary>
public sealed class HelpProfile
{
    /// <summary>How to get from opening the ROM to playing, such as a button to hold.</summary>
    public string Start { get; init; } = "";

    /// <summary>
    /// What controls do in the game, keyed by button ID or by the name of another control the
    /// board has (see <see cref="DeviceProfile.HelpControls"/>). Others show their usual purpose.
    /// </summary>
    public Dictionary<string, string> Controls { get; init; } = new();

    /// <summary>What to do in the game once this device is linked with another.</summary>
    public string Linked { get; init; } = "";

    /// <summary>Further advice, one sentence or two each.</summary>
    public string[] Tips { get; init; } = [];

    /// <summary>What the real device does and the emulator does not.</summary>
    public string[] Missing { get; init; } = [];
}
